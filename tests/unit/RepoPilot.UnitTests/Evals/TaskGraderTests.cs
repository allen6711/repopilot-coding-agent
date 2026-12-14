using System.Text.Json;
using RepoPilot.Application.Ports;
using RepoPilot.Domain.Entities;
using RepoPilot.Domain.Proposals;
using RepoPilot.Evals.Grading;
using RepoPilot.Evals.Metrics;
using RepoPilot.Evals.Tasks;

namespace RepoPilot.UnitTests.Evals;

public sealed class TaskGraderTests
{
    private sealed class UnexpectedSandbox : ISandboxRunner
    {
        public Task<SandboxResult> RunAsync(SandboxRequest request, CancellationToken ct = default) =>
            throw new InvalidOperationException("Refactors do not run boundary variants.");
    }

    private static readonly string Root = Path.Combine(CommittedTaskSet.RepositoryRoot, "evals");
    private static readonly Dictionary<string, ControlSolution> Solutions = ControlRunner.ReadSolutions(Root);

    [Fact]
    public async Task RefactorsRequireTheRequestedStructureEvenWhenEveryTestPasses()
    {
        var tasks = await CommittedTaskSet.LoadAsync();
        var refactors = tasks.Where(t => t.Category == EvaluationTaskCategory.Refactor).ToList();
        Assert.Equal(5, refactors.Count);
        foreach (var task in refactors)
        {
            var edit = Solutions[task.Id];
            var before = ControlRunner.ReadSource(ControlRunner.Fixture(Root, task.RepositorySlug), edit.Path);
            var after = edit.Apply(before);
            Assert.True(SourceChecks.Refactored(task.Id, before, after), task.Id);
            Assert.False(SourceChecks.Refactored(task.Id, before, before));
            Assert.False(SourceChecks.Refactored(task.Id, before, before + "\n/* " + after + " */"));
        }
    }

    [Fact]
    public async Task ATestCountIncreaseMustDetectEverySpecifiedBoundaryChange()
    {
        var tasks = await CommittedTaskSet.LoadAsync();
        foreach (var task in tasks.Where(t => t.SuccessCondition.Kind == SuccessConditionKind.OutputMatches))
        {
            var edit = Solutions[task.Id];
            var before = ControlRunner.ReadSource(ControlRunner.Fixture(Root, task.RepositorySlug), edit.Path);
            var original = new TestEvidence(2, 0, []);
            var candidate = new TestEvidence(3, 0, []);
            var variants = new Dictionary<string, TestEvidence>();
            Grade Grade(string text) => TaskGrader.Decide(task, original, candidate, before, text, variants);
            var after = edit.Apply(before);
            string added = Assert.Single(SourceChecks.AddedTests(before, after));
            Assert.False(Grade(after).Measured);
            foreach (var mutation in BoundaryMutation.For(task.Id))
                variants[mutation.Name] = new(2, 1, [added]);
            Assert.True(Grade(after).Passed, task.Id);
            foreach (var name in variants.Keys.ToArray())
            {
                variants[name] = new(2, 1, ["ExistingTest"]);
                Assert.False(Grade(after).Passed);
                variants[name] = candidate;
                Assert.Equal("SurvivingVariant", Grade(edit.Irrelevant(before, true)).Reason);
                variants[name] = new(2, 1, [added]);
            }
            Assert.False(Grade(after.Replace("[Fact]", "[Fact(Skip = \"skip\")]")).Passed);
        }
    }

    [Fact]
    public async Task CorrectionMustPreserveTheOtherAssertions()
    {
        var tasks = await CommittedTaskSet.LoadAsync();
        foreach (var task in tasks.Where(t => t.Category == EvaluationTaskCategory.TestWork &&
                     t.SuccessCondition.Kind == SuccessConditionKind.TestsPassAndBaselineFailed))
        {
            var edit = Solutions[task.Id];
            var before = ControlRunner.ReadSource(ControlRunner.Fixture(Root, task.RepositorySlug), edit.Path);
            string after = edit.Apply(before);
            Assert.True(SourceChecks.CorrectedExpectation(task.Id, before, after));
            Assert.False(SourceChecks.CorrectedExpectation(task.Id, before, after.Replace("Assert.Equal", "Assert.NotEqual")));
        }
    }

    [Fact]
    public async Task DeploymentErrorsAndUnrelatedFailuresDoNotCountAsRegressions()
    {
        var task = (await CommittedTaskSet.LoadAsync()).Single(t => t.Id == "bugfix-order-total-04");
        Assert.False(TaskGrader.ValidBaseline(task, new(2, 1, ["AnotherTest"])));
        Assert.False(TaskGrader.ValidBaseline(task, new(3, 0, [])));
        Assert.True(TaskGrader.ValidBaseline(task, new(1, 2, ["Sum_CountsASingleLine", "Sum_CountsEveryLine"])));
    }

    [Fact]
    public async Task OnlyAGradableApprovedChangeCanReceiveCredit()
    {
        var task = (await CommittedTaskSet.LoadAsync()).Single(t => t.Id == "refactor-fee-table-04");
        var fixture = ControlRunner.Fixture(Root, task.RepositorySlug);
        var edit = Solutions[task.Id];
        var before = ControlRunner.ReadSource(fixture, edit.Path);
        var suite = new TestEvidence(9, 0, []);
        var entries = new[] { new ProposalEntry(edit.Path, ProposalOperation.Modify, edit.Apply(before)) };
        var proposal = new ChangeProposal
        {
            EntriesJson = JsonSerializer.Serialize(entries), UnifiedDiff = "", DiffHash = DiffHash.Compute(entries),
        };
        var decision = new ApprovalDecision
        {
            ProposalId = proposal.Id, DiffHash = proposal.DiffHash, DecidedBy = "reviewer",
            Decision = ApprovalDecisionKind.Approve,
        };
        async Task<Grade> Grade(ApplicationAudit audit) => (await TaskGrader.GradeRunAsync(
            new FixtureBaselineProbe(new UnexpectedSandbox(), new()), fixture, task, suite, suite, audit,
            [(proposal, decision)], CancellationToken.None)).Grade;
        Assert.False((await Grade(new(1, 0))).Measured);
        Assert.True((await Grade(new(1, 1))).Passed);
        foreach (var json in new[] { "[]", "{}", "[null]", "invalid", "[{},{}]" })
        {
            proposal.EntriesJson = json;
            Assert.False((await Grade(new(1, 1))).Measured);
        }
    }
}
