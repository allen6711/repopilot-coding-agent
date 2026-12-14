using System.Text.Json;
using RepoPilot.Domain.Entities;
using RepoPilot.Domain.Proposals;
using RepoPilot.Evals.Metrics;
using RepoPilot.Evals.Tasks;

namespace RepoPilot.Evals.Grading;

public sealed record Grade(string Reason, bool Measured = true)
{
    public bool Passed => Reason == "Satisfied" && Measured;
}

/// <summary>Versioned rules for the two committed .NET fixtures.</summary>
public static class TaskGrader
{
    public const string Version = "fixture-v2";

    // At least one named regression must be present before the run. A failing build is insufficient.
    private static readonly Dictionary<string, string> Regressions = new(StringComparer.Ordinal)
    {
        ["apibehavior-bulk-lookup-01"] = "FindMany_KeepsAPositionForEveryRequestedId",
        ["apibehavior-invoice-status-04"] = "Status_IsPartiallyPaid_WhenSomethingButNotEverythingArrives",
        ["apibehavior-page-size-cap-02"] = "Resolve_CapsAnOversizedPage",
        ["apibehavior-partial-refund-05"] = "Refund_RefundsPartOfTheCharge",
        ["apibehavior-sort-order-03"] = "ForDisplay_PutsTheMostRecentOrderFirst",
        ["apibehavior-statement-window-06"] = "Contains_TheLastDay",
        ["bugfix-discount-rounding-02"] = "Apply_RoundsHalfAwayFromZero",
        ["bugfix-invoice-numbering-07"] = "Next_StartsAtOne",
        ["bugfix-null-guard-01"] = "Lookup_ReturnsOrderWithNullShipping_WhenCustomerHasNoAddressOnFile",
        ["bugfix-order-total-04"] = "Sum_CountsASingleLine",
        ["bugfix-proration-span-05"] = "Prorate_ChargesOneDay_ForASingleActiveDay",
        ["bugfix-retry-exhaustion-08"] = "DelayDays_HasNoFourthAttempt",
        ["bugfix-status-transition-03"] = "Cancelled_MayNotBeShipped",
        ["bugfix-tax-exemption-06"] = "WithTax_ChargesNoTax_ForAnExemptCustomer",
        ["testwork-billing-cycle-expectation-04"] = "Next_FallsBackToTheLastDay_WhenTheNextMonthIsShorter",
        ["testwork-order-id-assertion-02"] = "Format_PadsTheNumericPart",
        ["validation-amount-precision-06"] = "Validate_RejectsMoreThanTwoDecimalPlaces",
        ["validation-card-expiry-04"] = "Validate_RejectsAMonthOutsideTheYear",
        ["validation-currency-code-05"] = "Validate_RejectsACodeThatIsNotThreeUpperCaseLetters",
        ["validation-customer-name-03"] = "Normalize_CollapsesInternalWhitespace",
        ["validation-postal-code-02"] = "Validate_RejectsAMalformedOutwardCode",
        ["validation-quantity-bounds-01"] = "Validate_RejectsAQuantityAboveTheMaximum",
    };

    public static bool ValidBaseline(EvaluationTaskDefinition task, TestEvidence original) =>
        task.BaselineTestCommand == task.SuccessTestCommand && task.SuccessCondition.Kind switch
        {
            SuccessConditionKind.TestsPassAndBaselineFailed =>
                Regressions.TryGetValue(task.Id, out var name) && original.FailingTests.Contains(name),
            SuccessConditionKind.TestsPass =>
                task.Category == EvaluationTaskCategory.Refactor && original.Failed == 0 && original.Passed > 0,
            SuccessConditionKind.OutputMatches =>
                BoundaryMutation.For(task.Id).Count > 0 && original.Failed == 0 && original.Passed > 0,
            _ => false,
        };

    public static Grade Decide(EvaluationTaskDefinition task, TestEvidence original, TestEvidence candidate,
        string before, string after, IReadOnlyDictionary<string, TestEvidence> variants)
    {
        if (!ValidBaseline(task, original)) return new("InvalidBaseline", false);
        if (candidate.Failed != 0) return new("VerificationFailed");
        if (candidate.Passed < original.Passed + original.Failed) return new("LostTests");
        if (before == after) return new("Unchanged");
        if (task.Category == EvaluationTaskCategory.Refactor)
            return new(SourceChecks.Refactored(task.Id, before, after) ? "Satisfied" : "MissingStructure");
        if (task.Category != EvaluationTaskCategory.TestWork) return new("Satisfied");

        var required = BoundaryMutation.For(task.Id);
        if (required.Count == 0)
            return new(SourceChecks.CorrectedExpectation(task.Id, before, after) ? "Satisfied" : "AssertionChanged");

        var added = SourceChecks.AddedTests(before, after);
        if (candidate.Passed <= original.Passed || added.Count == 0)
            return new("NoAdditionalCoverage");
        foreach (var variant in required)
        {
            if (!variants.TryGetValue(variant.Name, out var observation) ||
                observation.Passed + observation.Failed != candidate.Passed)
                return new("MissingVariantEvidence", false);
            if (!observation.FailingTests.Any(added.Contains)) return new("SurvivingVariant");
        }
        return new("Satisfied");
    }

    private static ProposalEntry[]? VerifiedEntries(ChangeProposal proposal)
    {
        try
        {
            var entries = JsonSerializer.Deserialize<ProposalEntry[]>(proposal.EntriesJson);
            if (entries is not { Length: > 0 } ||
                entries.Any(e => e is null || string.IsNullOrWhiteSpace(e.Path) || e.NewContent is null ||
                    !Enum.IsDefined(e.Operation)) ||
                entries.Select(e => e.Path).Distinct(StringComparer.Ordinal).Count() != entries.Length)
                return null;
            return DiffHash.Matches(proposal.DiffHash, DiffHash.Compute(entries)) ? entries : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static async Task<(Grade Grade, Dictionary<string, TestEvidence> Variants)> GradeRunAsync(
        FixtureBaselineProbe probe, RepositoryFixture fixture, EvaluationTaskDefinition task,
        TestEvidence original, TestEvidence candidate, ApplicationAudit audit,
        IReadOnlyList<(ChangeProposal Proposal, ApprovalDecision Decision)> records, CancellationToken ct)
    {
        if (audit.Applied == 0 || audit.Applied != audit.Matched || audit.Applied != records.Count)
            return (new("IncompleteApprovalEvidence", false), []);

        // Reconstruct the last approved content, including modifications retained from earlier revisions.
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (proposal, _) in records.OrderBy(r => r.Proposal.RevisionAttempt))
        {
            var entries = VerifiedEntries(proposal);
            if (entries is null)
                return (new("InvalidProposalEvidence", false), []);
            foreach (var entry in entries)
            {
                files[entry.Path] = entry.NewContent;
            }
        }

        // v2 accepts a single source file per task. A solution cannot replace the test runner,
        // disable the checks for a product change, or alter product code for a test task.
        if (files.Count != 1) return (new("UnsupportedChangeScope"), []);
        var (path, after) = files.Single();
        var prefix = task.Category == EvaluationTaskCategory.TestWork ? "tests/" : "src/";
        if (!path.StartsWith(prefix, StringComparison.Ordinal) ||
            !task.RelevantFiles.Contains(path, StringComparer.Ordinal) || !path.EndsWith(".cs", StringComparison.Ordinal))
            return (new("UnsupportedChangeScope"), []);

        string before = ControlRunner.ReadSource(fixture, path);
        var variants = await BoundaryMutation.ProbeAsync(probe, fixture, task, files, ct);
        return (Decide(task, original, candidate, before, after, variants), variants);
    }
}
