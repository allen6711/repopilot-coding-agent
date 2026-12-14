using RepoPilot.Domain.Entities;
using RepoPilot.Domain.Workspace;
using RepoPilot.Evals.Tasks;

namespace RepoPilot.Evals.Grading;

/// <summary>Each variant changes exactly one boundary in the original product code.</summary>
public sealed record BoundaryMutation(string Name, string Path, string Before, string After)
{
    public static IReadOnlyList<BoundaryMutation> For(string taskId) => taskId switch
    {
        "testwork-credit-limit-boundary-05" =>
        [
            new("deny-exact-limit", "src/Billing/CreditLimit.cs", "charge <= limit.Value", "charge < limit.Value"),
        ],
        "testwork-dunning-coverage-03" =>
        [
            new("late-notice", "src/Billing/DunningSchedule.cs", ">= FinalNoticeDay", "> FinalNoticeDay"),
            new("late-suspension", "src/Billing/DunningSchedule.cs", ">= SuspendDay", "> SuspendDay"),
        ],
        "testwork-refund-boundary-01" =>
        [
            new("short-window", "src/Orders/RefundPolicy.cs", "<= WindowDays", "< WindowDays"),
            new("long-window", "src/Orders/RefundPolicy.cs", "<= WindowDays", "<= WindowDays + 1"),
        ],
        _ => [],
    };

    public static string ReplaceOnce(string source, string before, string after)
    {
        var at = source.IndexOf(before, StringComparison.Ordinal);
        if (before.Length == 0 || at < 0 || at != source.LastIndexOf(before, StringComparison.Ordinal))
        {
            throw new EvaluationRefusedException("A control edit no longer identifies exactly one source location.");
        }
        return source.Replace(before, after, StringComparison.Ordinal);
    }

    public static async Task<Dictionary<string, TestEvidence>> ProbeAsync(
        FixtureBaselineProbe probe, RepositoryFixture fixture, EvaluationTaskDefinition task,
        IReadOnlyDictionary<string, string> changes, CancellationToken ct)
    {
        var outcomes = new Dictionary<string, TestEvidence>();
        var root = WorkspaceRoot.ReadOnly(fixture.RootPath);
        foreach (var variant in For(task.Id))
        {
            var path = PathGuard.ResolveOrThrow(root, variant.Path, AccessIntent.Read);
            var original = await File.ReadAllTextAsync(path, ct);
            var files = new Dictionary<string, string>(changes, StringComparer.Ordinal)
            {
                [variant.Path] = ReplaceOnce(original, variant.Before, variant.After),
            };
            outcomes[variant.Name] = await probe.MeasureAsync(fixture, task.SuccessTestCommand, files, ct);
        }
        return outcomes;
    }
}
