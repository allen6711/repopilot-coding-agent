using RepoPilot.Infrastructure.Persistence.Repositories;
using RepoPilot.IntegrationTests.Infrastructure;
using Xunit;

namespace RepoPilot.IntegrationTests.Evals;

/// <summary>
/// Principle V: a published figure must be traceable to the measurement behind it.
/// <para>
/// A completion rate is a property of a model as much as of the system, and the
/// model is a configuration setting — `RepoPilot:ChatProvider:ModelId`. So an
/// evaluation that did not record which model it ran against produces a number
/// with no subject, and two evaluations differing only by that setting are
/// indistinguishable rows in the same results directory.
/// </para>
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EvaluationProvenanceTests(PostgresFixture postgres) : IDisposable
{
    private readonly List<string> _roots = [];
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }

        foreach (var root in _roots)
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [RequiresDockerFact]
    public async Task TheStoredEvaluationNamesTheModelBeforeAnyTaskRuns()
    {
        await using var db = postgres.CreateContext();

        var results = Directory.CreateTempSubdirectory("repopilot-results-").FullName;
        _roots.Add(results);

        var harness = ScriptedHarness.Build(
            db, results, _disposables, chatModelId: "model-under-test-9");

        // BeginAsync, not RunAsync: the record has to name the model while the
        // evaluation is still running, because that is when someone polling
        // /api/evaluations/{id} would ask what is producing the figures.
        var evaluation = await harness.BeginAsync();

        var stored = await new EfEvaluationStore(db).FindAsync(evaluation.Id);

        Assert.NotNull(stored);
        Assert.Equal("model-under-test-9", stored.ChatModelId);
    }
}
