using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RepoPilot.Application.Approval;
using RepoPilot.Application.Configuration;
using RepoPilot.Application.Runs;
using RepoPilot.Application.UseCases;
using RepoPilot.Evals;
using RepoPilot.Evals.Reporting;
using RepoPilot.Evals.Tasks;
using RepoPilot.Infrastructure.Events;
using RepoPilot.Infrastructure.Persistence;
using RepoPilot.Infrastructure.Persistence.Repositories;
using RepoPilot.Infrastructure.Providers;
using RepoPilot.Infrastructure.Retrieval;
using RepoPilot.IntegrationTests.Runs;
using RepoPilot.IntegrationTests.Security;

namespace RepoPilot.IntegrationTests.Evals;

/// <summary>
/// An <see cref="EvaluationHarness"/> over the real stores.
/// <para>
/// Only the pieces that would reach a model or a container are substituted, so
/// everything a test asserts on is the production type. Shared rather than rebuilt
/// per test class because the substitutions are the interesting part: two copies
/// would eventually substitute different things, and a harness test's value
/// depends entirely on what is real in it.
/// </para>
/// </summary>
internal static class ScriptedHarness
{
    /// <summary>
    /// Builds the harness.
    /// </summary>
    /// <param name="db">The context the real stores read and write.</param>
    /// <param name="resultsDirectory">Where the report is written.</param>
    /// <param name="disposables">
    /// Collects the temporary workspace provisioner, which holds a directory the
    /// caller has to clean up.
    /// </param>
    /// <param name="tasksDirectory">
    /// The task set to load, defaulting to the committed one.
    /// </param>
    /// <param name="chatModelId">
    /// What the substituted provider reports as its model, so a test can assert
    /// the harness recorded it.
    /// </param>
    internal static EvaluationHarness Build(
        RepoPilotDbContext db,
        string resultsDirectory,
        ICollection<IDisposable> disposables,
        string? tasksDirectory = null,
        string chatModelId = "scripted-model-1")
    {
        ArgumentNullException.ThrowIfNull(disposables);

        var recorder = new RunEventRecorder(new EfRunEventStore(db), new NullRunEventPublisher());
        var workspaces = new TempWorkspaceProvisioner();
        disposables.Add(workspaces);

        var orchestrator = new RunOrchestrator(
            new EfRunStore(db),
            new EfRepositoryFixtureStore(db),
            new EfProposalStore(db),
            new EfApprovalStore(db),
            workspaces,
            ScriptedAgent.ThatCannotFindAnything(),
            new ScriptedCapabilities(new EfProposalStore(db), testsPass: true, recorder),
            recorder,
            Options.Create(new RunConcurrencyOptions()),
            Options.Create(new RetrievalOptions()),
            new ScriptedBaselineContext());

        var decide = new DecideProposalUseCase(
            new EfProposalStore(db), new EfApprovalStore(db), new EfRunStore(db), recorder);

        return new EvaluationHarness(
            new EvaluationTaskLoader(tasksDirectory ?? CommittedArtifacts.TasksDirectory),
            new EfRepositoryFixtureStore(db),
            new EfRunStore(db),
            new EfProposalStore(db),
            new EfApprovalStore(db),
            new EfRunEventStore(db),
            new EfTestResultStore(db),
            new EfEvaluationStore(db),
            orchestrator,
            new ScriptedChatProvider(chatModelId),
            new ProgrammaticApproval(decide, new EfProposalStore(db), new EfRunStore(db)),
            new FixtureBaselineProbe(new RecordingSandbox(), new WorkspaceOptions()),
            new HybridRetriever(
                db,
                new DeterministicEmbeddingAdapter(RepoPilotDbContext.EmbeddingDimensions),
                new RetrievalOptions()),
            new ReportWriter(resultsDirectory),
            NullLogger<EvaluationHarness>.Instance);
    }
}
