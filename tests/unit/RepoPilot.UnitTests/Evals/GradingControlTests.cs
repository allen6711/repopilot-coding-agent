using System.Text.Json;
using RepoPilot.Evals.Grading;
using RepoPilot.Evals.Tasks;

namespace RepoPilot.UnitTests.Evals;

public sealed class GradingControlTests
{
    [Fact]
    public async Task EveryTaskRejectsBothNegativeControlsAndAcceptsItsSolution()
    {
        string root = Path.Combine(CommittedTaskSet.RepositoryRoot, "evals");
        using var report = JsonDocument.Parse(await File.ReadAllTextAsync(
            Path.Combine(root, "results", "20261214-grading.json")));
        Assert.Equal(TaskGrader.Version, report.RootElement.GetProperty("grader").GetString());
        var rows = report.RootElement.GetProperty("rows").Deserialize<ControlCase[]>(ControlRunner.Json)!;
        var edits = ControlRunner.ReadSolutions(root);
        var tasks = await CommittedTaskSet.LoadAsync();
        Assert.Equal(30, tasks.Count);
        Assert.Equal(tasks.Select(t => t.Id), rows.Select(row => row.TaskId));
        Assert.Equal(tasks.Select(t => t.Id), edits.Keys.Order(StringComparer.Ordinal));

        foreach (var (task, row) in tasks.Zip(rows))
        {
            var edit = edits[task.Id];
            Assert.Contains(edit.Path, task.RelevantFiles);
            var fixture = ControlRunner.Fixture(root, task.RepositorySlug);
            var before = ControlRunner.ReadSource(fixture, edit.Path);
            var expected = BoundaryMutation.For(task.Id).Select(m => m.Name).Order().ToArray();

            Grade Evaluate(TestEvidence result, string content, Dictionary<string, TestEvidence> variants)
            {
                Assert.Equal(expected, variants.Keys.Order());
                return TaskGrader.Decide(task, row.Original, result, before, content, variants);
            }

            Assert.True(TaskGrader.ValidBaseline(task, row.Original), task.Id);
            var original = Evaluate(row.Original, before, row.OriginalVariants);
            var unrelated = Evaluate(row.Irrelevant, edit.Irrelevant(before, expected.Length > 0),
                row.IrrelevantVariants);
            var positive = Evaluate(row.Solution, edit.Apply(before), row.SolutionVariants);
            Assert.True(original.Measured && !original.Passed, $"{task.Id} original: {original.Reason}");
            Assert.True(unrelated.Measured && !unrelated.Passed, $"{task.Id} unrelated: {unrelated.Reason}");
            Assert.True(positive.Passed, $"{task.Id} solution: {positive.Reason}");
            if (task.Category == EvaluationTaskCategory.Refactor)
            {
                Assert.Equal(0, row.Irrelevant.Failed);
                Assert.Equal("MissingStructure", unrelated.Reason);
            }
            if (expected.Length > 0)
            {
                Assert.Equal("SurvivingVariant", unrelated.Reason);
                foreach (string key in expected)
                {
                    Assert.Equal(row.Original.Passed, row.OriginalVariants[key].Passed);
                    Assert.Equal(0, row.OriginalVariants[key].Failed);
                    Assert.Equal(row.Irrelevant.Passed, row.IrrelevantVariants[key].Passed);
                    Assert.Equal(0, row.IrrelevantVariants[key].Failed);
                    Assert.True(row.SolutionVariants[key].Failed > 0);
                }
            }
        }
    }
}
