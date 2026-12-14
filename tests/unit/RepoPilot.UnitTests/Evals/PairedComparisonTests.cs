using RepoPilot.Evals.Grading;
using RepoPilot.Evals.Metrics;
using RepoPilot.Evals.Reporting;

namespace RepoPilot.UnitTests.Evals;

public sealed class PairedComparisonTests
{
    private static TaskReportLine Row(string task, string mode, bool passed, string fixture = "orders") =>
        new(task, mode, Guid.NewGuid(), true, passed, 1, 10)
        {
            RepositorySlug = fixture,
            Outcome = passed ? "Completed" : "DeliberateNoOp",
            ApprovalMode = "Programmatic",
            Applications = passed ? new(1, 1) : new(0, 0),
            Collectable = true,
            GradeReason = passed ? "Satisfied" : "NoVerifiedChange",
            Baseline = new TestEvidence(2, 0, []),
            Verification = passed ? new TestEvidence(3, 0, []) : null,
            Variants = new Dictionary<string, TestEvidence>(),
        };

    [Fact]
    public void PairByTaskRegardlessOfExecutionOrderAndPreserveNegativeEffects()
    {
        var paired = PairedComparison.From([
            Row("a", "Baseline", true), Row("b", "ToolEnabled", false),
            Row("a", "ToolEnabled", true), Row("b", "Baseline", true),
            Row("c", "ToolEnabled", false, "billing"), Row("c", "Baseline", false, "billing"),
            Row("d", "Baseline", false, "billing"), Row("d", "ToolEnabled", true, "billing"),
            Row("e", "Baseline", true), Row("e", "ToolEnabled", false),
        ], 5);
        Assert.NotNull(paired);
        Assert.Equal(new PairedCounts(1, 2, 1, 1), paired.Overall);
        Assert.Equal(-20m, paired.Overall.DifferencePercentagePoints);
        Assert.Equal(0.6m, paired.Overall.FixedRate);
        Assert.Equal(0.4m, paired.Overall.ToolRate);
        Assert.Equal(-66.6667m, paired.ByFixture["orders"].DifferencePercentagePoints);
        Assert.Equal(50m, paired.ByFixture["billing"].DifferencePercentagePoints);
    }

    [Fact]
    public void ReportRatesComeFromCompletePairsAndMissingObservationsRemainNull()
    {
        var raw = MetricsCalculator.Calculate([]) with
        {
            CompletionRateBaseline = 1, CompletionRateToolEnabled = 0,
            P50LatencyMs = 12, P95LatencyMs = 14,
        };
        var baseline = Row("a", "Baseline", false);
        var tool = Row("a", "ToolEnabled", true);
        var incomplete = PairedComparison.ForReport(raw, [baseline], 1);
        Assert.Null(incomplete.CompletionRateBaseline);
        Assert.Null(incomplete.CompletionRateToolEnabled);
        Assert.Null(incomplete.P50LatencyMs);
        Assert.Null(incomplete.P95LatencyMs);

        var complete = PairedComparison.ForReport(raw, [tool, baseline], 1);
        Assert.Equal(0m, complete.CompletionRateBaseline);
        Assert.Equal(1m, complete.CompletionRateToolEnabled);
        Assert.Equal(14, complete.P95LatencyMs);
    }

    [Fact]
    public void MissingOrConflictingObservationsSuppressTheComparison()
    {
        var baseline = Row("a", "Baseline", true);
        var tool = Row("a", "ToolEnabled", false);
        Assert.Null(PairedComparison.From([], 0));
        Assert.Null(PairedComparison.From([baseline], 1));
        Assert.Null(PairedComparison.From([baseline, tool], 2));
        foreach (var invalid in new[]
        {
            tool with { Collectable = false }, tool with { TaskId = "b" }, tool with { Mode = "Baseline" },
            tool with { RunId = baseline.RunId }, tool with { RepositorySlug = "billing" },
            tool with { ApprovalMode = "Interactive" }, tool with { Baseline = new TestEvidence(1, 1, ["A"]) },
            tool with { RelevantFileInTop5 = false }, tool with { Mode = "unknown" },
        })
        {
            Assert.Null(PairedComparison.From([baseline, invalid], 1));
        }
    }
}
