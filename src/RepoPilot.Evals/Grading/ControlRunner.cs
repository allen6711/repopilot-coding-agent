using System.Text.Json;
using RepoPilot.Domain.Entities;
using RepoPilot.Domain.Workspace;
using RepoPilot.Evals.Tasks;

namespace RepoPilot.Evals.Grading;

public sealed record ControlEdit(string Before, string After);

public sealed record ControlSolution(string Path, ControlEdit[] Edits)
{
    public string Apply(string content) => Edits.Aggregate(content,
        (current, edit) => BoundaryMutation.ReplaceOnce(current, edit.Before, edit.After));

    public string Irrelevant(string content, bool testAddition)
    {
        if (!testAddition) return "// Formatting review only.\n" + content;

        // This test increases the pass count without exercising the requested boundary.
        return content.Insert(content.LastIndexOf('}'), """
                [Fact]
                public void AdditionalExample() => Assert.Equal(4, Math.Abs(-4));

            """);
    }
}

public sealed record ControlCase(string TaskId, TestEvidence Original, TestEvidence Irrelevant,
    TestEvidence Solution, Dictionary<string, TestEvidence> OriginalVariants,
    Dictionary<string, TestEvidence> IrrelevantVariants, Dictionary<string, TestEvidence> SolutionVariants);

/// <summary>Exercise grading inputs on clean copies without invoking the model or the approval workflow.</summary>
public sealed class ControlRunner(FixtureBaselineProbe probe)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static Dictionary<string, ControlSolution> ReadSolutions(string root) =>
        JsonSerializer.Deserialize<Dictionary<string, ControlSolution>>(
            File.ReadAllText(Path.Combine(root, "controls", "v2.json")), Json)
            ?? throw new EvaluationRefusedException("Missing control cases.");

    public static RepositoryFixture Fixture(string root, string slug)
    {
        if (slug is not ("sample-dotnet-api" or "sample-dotnet-billing"))
            throw new EvaluationRefusedException("Control runs require a known synthetic fixture.");

        var path = Path.GetFullPath(Path.Combine(root, "fixtures", slug));
        return new RepositoryFixture
        {
            Slug = slug, DisplayName = slug, RootPath = path,
            TestConfigJson = File.ReadAllText(Path.Combine(path, "repopilot.fixture.json")),
        };
    }

    public static string ReadSource(RepositoryFixture fixture, string path) =>
        File.ReadAllText(PathGuard.ResolveOrThrow(WorkspaceRoot.ReadOnly(fixture.RootPath), path, AccessIntent.Read));

    public async Task CollectAsync(string root, string destination, CancellationToken ct)
    {
        var tasks = await new EvaluationTaskLoader(Path.Combine(root, "tasks")).LoadAsync(ct);
        var solutions = ReadSolutions(root);
        if (tasks.Count != 30 || !tasks.Select(t => t.Id).SequenceEqual(solutions.Keys.Order(StringComparer.Ordinal)))
            throw new EvaluationRefusedException("The control catalog must cover the full task set.");

        Directory.CreateDirectory(destination);
        var options = new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct };
        await Parallel.ForEachAsync(tasks, options, async (task, token) =>
        {
            var fixture = Fixture(root, task.RepositorySlug);
            var solution = solutions[task.Id];
            var content = ReadSource(fixture, solution.Path);
            bool testAddition = BoundaryMutation.For(task.Id).Count > 0;
            var original = new Dictionary<string, string>();
            var unrelated = new Dictionary<string, string>
            {
                [solution.Path] = solution.Irrelevant(content, testAddition),
            };
            var changed = new Dictionary<string, string> { [solution.Path] = solution.Apply(content) };

            Task<TestEvidence> Run(Dictionary<string, string> edits, string command) =>
                probe.MeasureAsync(fixture, command, edits, token);
            Task<Dictionary<string, TestEvidence>> Mutate(Dictionary<string, string> edits) =>
                BoundaryMutation.ProbeAsync(probe, fixture, task, edits, token);

            Console.WriteLine($"Checking {task.Id}");
            var row = new ControlCase(task.Id, await Run(original, task.BaselineTestCommand),
                await Run(unrelated, task.SuccessTestCommand), await Run(changed, task.SuccessTestCommand),
                await Mutate(original), await Mutate(unrelated), await Mutate(changed));

            string path = Path.Combine(destination, task.Id + ".json");
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            await JsonSerializer.SerializeAsync(file, row, Json, token);
        });
    }
}
