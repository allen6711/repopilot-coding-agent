using System.Text.Json;
using RepoPilot.Domain.Entities;
using RepoPilot.Evals.Metrics;
using RepoPilot.Evals.Modes;

namespace RepoPilot.UnitTests.Evals;

public sealed class ApplicationAuditTests
{
    [Fact]
    public void AnUnusedDecisionCannotCoverARepeatedWrite()
    {
        var run = Guid.NewGuid();
        var first = Record(run);
        var second = Record(run);
        var write = Write(first.Proposal);
        var audit = ApplicationAudit.Measure(run, ApprovalMode.Interactive,
            [write, write, new RunEvent { ToolName = "read_file" }], [first, second]);
        Assert.Equal(new ApplicationAudit(2, 1), audit);
    }

    [Theory]
    [InlineData("mode")]
    [InlineData("hash")]
    [InlineData("late")]
    [InlineData("run")]
    [InlineData("reject")]
    [InlineData("invalid")]
    [InlineData("missing")]
    public void MismatchesLeaveTheApplicationUncovered(string fault)
    {
        var run = Guid.NewGuid();
        var (proposal, decision) = Record(run);
        var write = Write(proposal);
        switch (fault)
        {
            case "mode": decision.Mode = ApprovalMode.Programmatic; break;
            case "hash": decision.DiffHash = proposal.DiffHash = "changed"; break;
            case "late": decision.DecidedAt = write.StartedAt.AddSeconds(1); break;
            case "run": decision.RunId = Guid.NewGuid(); break;
            case "reject": decision.Decision = ApprovalDecisionKind.Reject; break;
            case "invalid": write.ArgumentsSummary = "{"; break;
            case "missing": write.ArgumentsSummary = null; break;
        }
        Assert.Equal(new ApplicationAudit(1, 0),
            ApplicationAudit.Measure(run, ApprovalMode.Interactive, [write], [(proposal, decision)]));
    }

    [Fact]
    public void EachConditionRunsFirstOnHalfOfThirtyTasks()
    {
        var pairs = Enumerable.Range(0, 30).Select(i => BaselineMode.ConditionsFor(i).ToArray()).ToList();
        Assert.All(pairs, pair => Assert.Equal(2, pair.Distinct().Count()));
        Assert.Equal(15, pairs.Count(pair => pair[0] == EvaluationMode.Baseline));
    }

    private static (ChangeProposal Proposal, ApprovalDecision Decision) Record(Guid run)
    {
        var proposal = new ChangeProposal
        {
            RunId = run, DiffHash = "content", UnifiedDiff = "", EntriesJson = "[]",
        };
        return (proposal, new ApprovalDecision
        {
            RunId = run, ProposalId = proposal.Id, Decision = ApprovalDecisionKind.Approve,
            DecidedBy = "reviewer", DiffHash = proposal.DiffHash,
        });
    }

    private static RunEvent Write(ChangeProposal proposal) => new()
    {
        RunId = proposal.RunId, EventType = RunEventType.ToolCall, ToolName = "apply_patch",
        ArgumentsSummary = JsonSerializer.Serialize(new
        {
            proposal_id = proposal.Id, diff_hash = proposal.DiffHash, approval_mode = "Interactive",
        }),
    };
}
