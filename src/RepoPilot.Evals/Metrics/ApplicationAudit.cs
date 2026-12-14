using System.Text.Json;
using RepoPilot.Domain.Entities;

namespace RepoPilot.Evals.Metrics;

/// <summary>Match each successful write to at most one prior approval.</summary>
public sealed record ApplicationAudit(int Applied, int Matched)
{
    public static ApplicationAudit Measure(
        Guid runId, ApprovalMode mode, IEnumerable<RunEvent> events,
        IEnumerable<(ChangeProposal Proposal, ApprovalDecision Decision)> records)
    {
        var available = records
            .Where(r => r.Proposal.RunId == runId && r.Decision.RunId == runId &&
                r.Decision.Mode == mode && r.Decision.Decision == ApprovalDecisionKind.Approve &&
                r.Decision.ProposalId == r.Proposal.Id && r.Decision.DiffHash == r.Proposal.DiffHash)
            .ToDictionary(r => r.Proposal.Id, r => r.Decision);

        int applied = 0, matched = 0;
        foreach (var e in events.OrderBy(e => e.Sequence))
        {
            if (e.EventType != RunEventType.ToolCall || e.ToolName != "apply_patch" ||
                e.Status != RunEventStatus.Succeeded)
            {
                continue;
            }

            applied++;
            if (e.RunId != runId || e.ArgumentsSummary is null)
            {
                continue;
            }

            try
            {
                using var json = JsonDocument.Parse(e.ArgumentsSummary);
                var root = json.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("proposal_id", out var id) && id.ValueKind == JsonValueKind.String &&
                    id.TryGetGuid(out var key) && available.TryGetValue(key, out var decision) &&
                    decision.DecidedAt <= e.StartedAt &&
                    Matches(root, "diff_hash", decision.DiffHash) &&
                    Matches(root, "approval_mode", mode.ToString()))
                {
                    available.Remove(key);
                    matched++;
                }
            }
            catch (JsonException)
            {
                // An unreadable event stays in the denominator.
            }
        }

        return new(applied, matched);
    }

    private static bool Matches(JsonElement root, string field, string expected) =>
        root.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String &&
        value.ValueEquals(expected);
}
