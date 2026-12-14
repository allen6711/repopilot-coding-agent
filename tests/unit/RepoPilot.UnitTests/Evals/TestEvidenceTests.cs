using RepoPilot.Evals.Grading;

namespace RepoPilot.UnitTests.Evals;

public sealed class TestEvidenceTests
{
    private const string Summary = "Failed:  1, Passed:  2, Skipped:  0, Total:  3, Duration: 9 ms";
    private const string Output = "  Failed Orders.Tests.OrdersTests.KeepsOrder(id: 1) [5 ms]\n" + Summary;

    [Fact]
    public void FailingTestsNeedACompletedSuiteAndMethodNames()
    {
        var result = TestEvidence.Parse(false, 1, false, Output);
        Assert.NotNull(result);
        Assert.Equal("KeepsOrder", Assert.Single(result.FailingTests));
        Assert.Equal(2, result.Passed);
        Assert.Equal(1, result.Failed);
    }

    [Fact]
    public void BadOutputCannotSupplyBaselineEvidence()
    {
        foreach (var output in new[]
        {
            "error CS1002", Summary, Output + Output, Output.Replace("Total:  3", "Total:  4"),
            Output.Replace("Skipped:  0", "Skipped:  1"), Output.Replace("Total:  3", "Total:  0"),
        })
        {
            Assert.Null(TestEvidence.Parse(false, 1, false, output));
        }
        Assert.Null(TestEvidence.Parse(false, 125, false, Output));
        Assert.Null(TestEvidence.Parse(false, 1, true, Output));
        Assert.Null(TestEvidence.Parse(true, 0, false, Output));
    }

    [Fact]
    public void EmptyOrRepeatedEditAnchorsAreRefused()
    {
        foreach (var anchor in new[] { "A", "C", "" })
        {
            Assert.Throws<RepoPilot.Evals.EvaluationRefusedException>(() =>
                BoundaryMutation.ReplaceOnce("ABA", anchor, "X"));
        }
        Assert.Equal("AXA", BoundaryMutation.ReplaceOnce("ABA", "B", "X"));
    }
}
