using RepoPilot.Domain.Entities;
using RepoPilot.Evals.Reporting;

namespace RepoPilot.Evals.Metrics;

public sealed record PairedCounts(int Both, int FixedOnly, int ToolOnly, int Neither)
{
    public int Pairs => Both + FixedOnly + ToolOnly + Neither;
    public decimal FixedRate => Rate(Both + FixedOnly);
    public decimal ToolRate => Rate(Both + ToolOnly);
    public decimal DifferencePercentagePoints =>
        Math.Round(100m * (ToolOnly - FixedOnly) / Pairs, 4, MidpointRounding.AwayFromZero);

    private decimal Rate(int count) => Math.Round((decimal)count / Pairs, 4, MidpointRounding.AwayFromZero);
}

/// <summary>A pair is a task observed in both conditions on the same fixture.</summary>
public sealed record PairedComparison(PairedCounts Overall, IReadOnlyDictionary<string, PairedCounts> ByFixture)
{
    private sealed record Pair(string Fixture, bool Fixed, bool Tool);

    public static EvaluationMetrics ForReport(EvaluationMetrics measured, IReadOnlyList<TaskReportLine> rows,
        int expectedTasks)
    {
        var counts = From(rows, expectedTasks)?.Overall;
        return measured with
        {
            CompletionRateBaseline = counts?.FixedRate,
            CompletionRateToolEnabled = counts?.ToolRate,
            P50LatencyMs = counts is null ? null : measured.P50LatencyMs,
            P95LatencyMs = counts is null ? null : measured.P95LatencyMs,
        };
    }

    public static PairedComparison? From(IReadOnlyList<TaskReportLine> rows, int expectedTasks)
    {
        if (expectedTasks <= 0 || rows.Count != 2L * expectedTasks ||
            rows.Any(r => !r.Collectable || r.RunId == Guid.Empty ||
                string.IsNullOrWhiteSpace(r.TaskId) || string.IsNullOrWhiteSpace(r.RepositorySlug)) ||
            rows.Select(r => r.ApprovalMode).Distinct(StringComparer.Ordinal).Count() != 1 ||
            rows.Select(r => r.RunId).Distinct().Count() != rows.Count)
            return null;

        var pairs = new List<Pair>(expectedTasks);
        foreach (var group in rows.GroupBy(r => r.TaskId, StringComparer.Ordinal))
        {
            if (group.Count() != 2) return null;
            var baseline = group.FirstOrDefault(r => r.Mode == nameof(EvaluationMode.Baseline));
            var tools = group.FirstOrDefault(r => r.Mode == nameof(EvaluationMode.ToolEnabled));
            if (baseline is null || tools is null || baseline.RepositorySlug != tools.RepositorySlug ||
                baseline.RelevantFileInTop5 != tools.RelevantFileInTop5 ||
                baseline.Baseline.Passed != tools.Baseline.Passed ||
                baseline.Baseline.Failed != tools.Baseline.Failed ||
                !baseline.Baseline.FailingTests.Order(StringComparer.Ordinal)
                    .SequenceEqual(tools.Baseline.FailingTests.Order(StringComparer.Ordinal)))
                return null;

            pairs.Add(new Pair(baseline.RepositorySlug, baseline.SuccessConditionMet, tools.SuccessConditionMet));
        }

        return new PairedComparison(Count(pairs), pairs.GroupBy(p => p.Fixture, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => Count(group), StringComparer.Ordinal));
    }

    private static PairedCounts Count(IEnumerable<Pair> pairs)
    {
        int both = 0, fixedOnly = 0, toolOnly = 0, neither = 0;
        foreach (var pair in pairs)
        {
            switch (pair.Fixed, pair.Tool)
            {
                case (true, true): both++; break;
                case (true, false): fixedOnly++; break;
                case (false, true): toolOnly++; break;
                case (false, false): neither++; break;
            }
        }
        return new(both, fixedOnly, toolOnly, neither);
    }
}
