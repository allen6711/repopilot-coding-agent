using RepoPilot.Domain.Entities;
using RepoPilot.Domain.Workspace;
using RepoPilot.Evals.Metrics;
using RepoPilot.Evals.Reporting;
using Xunit;

namespace RepoPilot.UnitTests.Evals;

/// <summary>
/// The committed report carries the model that produced it (Principle V).
/// <para>
/// Checked on the pure builder rather than through a run, because the risk is a
/// field silently dropped in translation: the entity can hold the model id and the
/// report still omit it, and the report is the artefact a README quotes from.
/// </para>
/// </summary>
public sealed class ReportProvenanceTests
{
    private static EvaluationMetrics Metrics() =>
        new(
            TaskCount: 1,
            RecallAt5: 1.0m,
            CompletionRateToolEnabled: 1.0m,
            CompletionRateBaseline: 0m,
            ApprovalCoverage: 1.0m,
            InteractiveApprovals: 0,
            ProgrammaticApprovals: 1,
            ToolSuccessRate: 1.0m,
            AvgToolCallsPerCompletedTask: 3m,
            P50LatencyMs: 10,
            P95LatencyMs: 20);

    [Fact]
    public void TheReportNamesTheModelTheEvaluationRecorded()
    {
        var report = ReportWriter.Build(
            new EvaluationRun { TaskCount = 1, ChatModelId = "claude-opus-5" },
            taskSetSize: 1,
            Metrics(),
            new ApprovalCoverageVerdict(false, "ok"),
            new RefusalSummary(0, new Dictionary<PathRefusalReason, int>(), 0, 0),
            []);

        Assert.Equal("claude-opus-5", report.ChatModelId);
    }

    [Fact]
    public void AnEvaluationWithNoRecordedModelReportsNullRatherThanAGuess()
    {
        // Null is the honest answer for a record written before the adapter was
        // asked. Substituting a default here would put a model name on figures it
        // did not produce, which is the exact failure Principle V is about.
        var report = ReportWriter.Build(
            new EvaluationRun { TaskCount = 1 },
            taskSetSize: 1,
            Metrics(),
            new ApprovalCoverageVerdict(false, "ok"),
            new RefusalSummary(0, new Dictionary<PathRefusalReason, int>(), 0, 0),
            []);

        Assert.Null(report.ChatModelId);
    }
}
