using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RepoPilot.Agent.Hosting;
using RepoPilot.Evals;
using RepoPilot.Evals.Grading;
using RepoPilot.Evals.Hosting;
using RepoPilot.Evals.Tasks;
using RepoPilot.Evals.Modes;

// The evaluation CLI (FR-034).
//
// It composes the same services the API does and drives RunOrchestrator directly.
// There is no evaluation-specific run path: the figures this prints describe the
// system the API serves, or they describe nothing worth publishing.

// `--output <path>` writes the report to exactly that file, as quickstart.md
// documents. Read here rather than bound as configuration because it names one
// file for one invocation, not a setting a deployment carries.
var outputIndex = Array.IndexOf(args, "--output");
var reportPath = outputIndex >= 0 && outputIndex + 1 < args.Length
    ? args[outputIndex + 1]
    : null;

if (outputIndex >= 0 && reportPath is null)
{
    Console.Error.WriteLine("--output needs a file path.");
    return 64;
}

// `--retrieval-only` measures Hit@5 and stops there. It is the half of an
// evaluation that needs no model provider, because embeddings are deterministic
// and retrieval is a function of committed fixture content — so it is the half
// that can run in a checkout with no credential, no Docker daemon, and no spend
// (FR-032, SC-005).
var retrievalOnly = Array.IndexOf(args, "--retrieval-only") >= 0;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddRepoPilotCore(builder.Configuration);
builder.Services.AddEvaluationHarness(builder.Configuration);

using var host = builder.Build();

var logger = host.Services.GetRequiredService<ILoggerFactory>()
    .CreateLogger("RepoPilot.Evals");

// Ctrl-C stops the evaluation between tasks rather than killing it mid-run: a
// run interrupted after its change was applied but before its result was
// recorded would leave a working copy behind and a measurement that never
// existed.
using var stopping = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stopping.Cancel();
};

await using var scope = host.Services.CreateAsyncScope();

try
{
    if (args.Contains("--collect-controls"))
    {
        if (args.Length != 3 || args[0] != "--collect-controls" || args[1] != "--output" ||
            string.IsNullOrWhiteSpace(reportPath))
        {
            Console.Error.WriteLine("Usage: --collect-controls --output <new directory>");
            return 64;
        }
        var probe = scope.ServiceProvider.GetRequiredService<FixtureBaselineProbe>();
        await new ControlRunner(probe).CollectAsync("evals", reportPath, stopping.Token);
        return 0;
    }

    if (retrievalOnly)
    {
        var retrieval = scope.ServiceProvider.GetRequiredService<RetrievalOnlyEvaluation>();
        await retrieval.MeasureAsync(reportPath, stopping.Token);

        // No gate. tasks.md records that SC-005 is reported rather than gated,
        // and a threshold here would quietly turn a published figure into a
        // build condition the spec does not ask for.
        return 0;
    }

    var harness = scope.ServiceProvider.GetRequiredService<EvaluationHarness>();
    var evaluation = await harness.RunAsync(reportPath, stopping.Token);

    logger.LogInformation(
        "Evaluation {Id}: {Tasks} tasks, Hit@5 {Recall}, completion {Tool} tool-enabled / " +
        "{Baseline} baseline, approval coverage {Coverage}.",
        evaluation.Id,
        evaluation.TaskCount,
        Format(evaluation.RecallAt5),
        Format(evaluation.CompletionRateToolEnabled),
        Format(evaluation.CompletionRateBaseline),
        Format(evaluation.ApprovalCoverage));

    if (evaluation.Flagged) return 2;
    if (evaluation.CompletionRateBaseline is null || evaluation.CompletionRateToolEnabled is null)
    {
        logger.LogError("Incomplete evaluation. Inspect the per-task evidence before repeating the pass.");
        return 3;
    }
    return 0;
}
catch (OperationCanceledException) when (stopping.IsCancellationRequested)
{
    logger.LogWarning("Evaluation cancelled.");
    return 130;
}
catch (EvaluationRefusedException ex)
{
    logger.LogError("{Message}", ex.Message);
    return 1;
}

static string Format(decimal? value) =>
    value is null ? "not measured" : value.Value.ToString("P2");
