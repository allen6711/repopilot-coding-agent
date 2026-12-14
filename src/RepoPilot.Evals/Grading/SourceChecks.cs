using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RepoPilot.Evals.Grading;

/// <summary>Conservative, fixture-specific structural checks. Compilation stays inside Docker.</summary>
public static class SourceChecks
{
    private static CompilationUnitSyntax Parse(string text) => SyntaxFactory.ParseCompilationUnit(text);

    private static IEnumerable<T> Nodes<T>(SyntaxNode root) where T : SyntaxNode =>
        root.DescendantNodes().OfType<T>();

    private static HashSet<string> Calls(SyntaxNode root) =>
        Nodes<InvocationExpressionSyntax>(root)
            .Select(call => call.Expression switch
            {
                IdentifierNameSyntax name => name.Identifier.ValueText,
                MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
                _ => "",
            }).ToHashSet(StringComparer.Ordinal);

    private static bool Projection(ClassDeclarationSyntax type)
    {
        var constructors = Nodes<ObjectCreationExpressionSyntax>(type)
            .Where(node => node.Type.ToString() == "OrderView").ToArray();
        if (constructors.Length != 1) return false;
        var owner = constructors[0].Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        if (owner is null) return false;
        var publicMethods = type.Members.OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText is "ForDetail" or "ForList").ToArray();
        return publicMethods.Length == 2 &&
            publicMethods.All(method => method == owner || Calls(method).Contains(owner.Identifier.ValueText) ||
                Nodes<ArgumentSyntax>(method).Any(a => a.Expression.ToString() == owner.Identifier.ValueText));
    }

    private static bool Loyalty(ClassDeclarationSyntax type)
    {
        var points = type.Members.OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "PointsFor");
        if (points is null) return false;
        var calls = Calls(points);
        var thresholds = Nodes<LiteralExpressionSyntax>(type).Select(n => n.Token.Value).OfType<decimal>().ToArray();
        return calls.Contains("For") && calls.Contains("PointsPerPound") &&
            new[] { 250m, 1500m, 5000m }.All(amount => thresholds.Count(x => x == amount) == 1);
    }

    private static bool FeeTable(ClassDeclarationSyntax type)
    {
        var numbers = Nodes<LiteralExpressionSyntax>(type).Select(n => n.Token.Value).OfType<decimal>().ToArray();
        return Nodes<InvocationExpressionSyntax>(type).Count(n =>
                   n.Expression is MemberAccessExpressionSyntax m && m.Name.Identifier.ValueText == "Round") == 1 &&
               new[] { .2m, .014m, .029m, .01m, .02m, .015m }.All(rate => numbers.Count(x => x == rate) == 1) &&
               (Nodes<SwitchExpressionSyntax>(type).Any() || Nodes<InitializerExpressionSyntax>(type).Any());
    }

    private static bool Shipping(ClassDeclarationSyntax type) =>
        Nodes<MethodDeclarationSyntax>(type).Any(m => m.Identifier.ValueText == "Charge") &&
        type.DescendantNodes().Where(IsBranch).All(n => n.Ancestors().Count(IsBranch) < 2);

    private static bool IsBranch(SyntaxNode node) =>
        node is IfStatementSyntax or ConditionalExpressionSyntax or SwitchExpressionSyntax or SwitchStatementSyntax;

    private static bool Receipt(ClassDeclarationSyntax type)
    {
        var render = type.Members.OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == "Render");
        if (render is null) return false;
        var calls = Calls(render);
        return Nodes<IdentifierNameSyntax>(render).Any(n => n.Identifier.ValueText == "StringBuilder") &&
               calls.Overlaps(["Append", "AppendFormat", "AppendLine"]) &&
               (calls.Overlaps(["PadRight", "AppendFormat"]) || Nodes<InterpolationAlignmentClauseSyntax>(render).Any()) &&
               !Nodes<WhileStatementSyntax>(render).Any();
    }

    public static bool Refactored(string id, string before, string after)
    {
        var candidate = Parse(after);
        if (candidate.ContainsDiagnostics || candidate.IsEquivalentTo(Parse(before))) return false;
        return Nodes<ClassDeclarationSyntax>(candidate).Any(type => (id, type.Identifier.ValueText) switch
        {
            ("refactor-duplicate-projection-01", "OrderProjection") => Projection(type),
            ("refactor-fee-table-04", "FeeSchedule") => FeeTable(type),
            ("refactor-magic-numbers-03", "LoyaltyTiers") => Loyalty(type),
            ("refactor-nested-conditionals-02", "ShippingCostRules") => Shipping(type),
            ("refactor-receipt-building-05", "ReceiptFormatter") => Receipt(type),
            _ => false,
        });
    }

    public static bool CorrectedExpectation(string id, string before, string after)
    {
        string expected = id switch
        {
            "testwork-billing-cycle-expectation-04" =>
                BoundaryMutation.ReplaceOnce(before, "2026, 2, 27", "2026, 2, 28"),
            "testwork-order-id-assertion-02" =>
                BoundaryMutation.ReplaceOnce(before, "ORD-0000042", "ORD-00000042"),
            _ => throw new EvaluationRefusedException("No expectation rule for this task."),
        };
        return Parse(expected).IsEquivalentTo(Parse(after));
    }

    public static HashSet<string> AddedTests(string before, string after)
    {
        var original = Parse(before);
        var candidate = Parse(after);
        if (candidate.ContainsDiagnostics || candidate.ContainsDirectives) return [];
        var oldMethods = Nodes<MethodDeclarationSyntax>(original).ToArray();
        var added = Nodes<MethodDeclarationSyntax>(candidate)
            .Where(method => !oldMethods.Any(old => old.IsEquivalentTo(method))).ToArray();
        if (added.Length == 0 || !original.IsEquivalentTo(candidate.RemoveNodes(added, SyntaxRemoveOptions.KeepNoTrivia)))
            return [];

        return added.Where(method => method.AttributeLists.SelectMany(a => a.Attributes)
                .Any(a => a.Name.ToString() is "Fact" or "Theory" or "Xunit.Fact" or "Xunit.Theory"))
            .Select(method => method.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
    }
}
