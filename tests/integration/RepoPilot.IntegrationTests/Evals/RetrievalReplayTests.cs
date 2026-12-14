using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RepoPilot.Application.Configuration;
using RepoPilot.Evals.Metrics;
using RepoPilot.Evals.Reporting;
using RepoPilot.Evals.Tasks;
using RepoPilot.Infrastructure.Persistence;
using RepoPilot.Infrastructure.Providers;
using RepoPilot.IntegrationTests.Infrastructure;
using Xunit;

namespace RepoPilot.IntegrationTests.Evals;

[Collection(PostgresCollection.Name)]
public sealed class RetrievalReplayTests(PostgresFixture postgres)
{
    [RequiresDockerFact]
    public async Task ReplayCommittedQueriesOnTwoIndependentIndexes()
    {
        var output = Environment.GetEnvironmentVariable("REPOPILOT_REPLAY_OUTPUT");
        var inputs = Environment.GetEnvironmentVariable("REPOPILOT_REPLAY_INPUTS")
            ?? Path.Combine(CommittedArtifacts.RepositoryRoot, "evals");
        var tasks = await new EvaluationTaskLoader(Path.Combine(inputs, "tasks")).LoadAsync();
        Assert.NotEmpty(tasks);
        var slugs = tasks.Select(t => t.RepositorySlug).Distinct().Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["sample-dotnet-api", "sample-dotnet-billing"], slugs);

        await using var db = postgres.CreateContext();
        var retriever = CommittedFixtureIndexer.Retriever(db);
        var timings = new Dictionary<string, double[]>();
        var builds = new List<object>();
        var passes = new Dictionary<string, RetrievalTaskLine[]>();
        var start = DateTimeOffset.UtcNow;
        for (var build = 0; build < 2; build++)
        {
            var ids = new Dictionary<string, Guid>();
            foreach (var slug in slugs)
            {
                var clock = Stopwatch.StartNew();
                var fixture = await CommittedFixtureIndexer.IndexOnceAsync(db, slug, Path.Combine(inputs, "fixtures"));
                clock.Stop();
                Assert.True(fixture.IncludedFileCount > 0);
                ids[slug] = fixture.Id;
                builds.Add(new
                {
                    build, slug, fixture.IncludedFileCount, fixture.ActiveIndexVersion,
                    chunks = await db.IndexEntries.CountAsync(e => e.RepositoryId == fixture.Id),
                    milliseconds = clock.Elapsed.TotalMilliseconds,
                });
            }

            int count = build == 1 ? 1 : output is null ? 2 : 6;
            for (var pass = 0; pass < count; pass++)
            {
                string name = build == 1 ? "rebuilt" : pass == 0 ? "initial" : $"warm{pass}";
                var rows = new List<RetrievalTaskLine>();
                var samples = new List<double>();
                foreach (var task in tasks)
                {
                    Assert.NotEmpty(task.RelevantFiles);
                    var clock = Stopwatch.StartNew();
                    var (hit, paths) = await RecallAt5.MeasureAsync(retriever, ids[task.RepositorySlug], task);
                    samples.Add(clock.Elapsed.TotalMilliseconds);
                    rows.Add(new(task.Id, task.RepositorySlug, hit, task.RelevantFiles, paths));
                }
                passes[name] = rows.ToArray();
                timings[name] = samples.ToArray();
            }
        }

        if (output is not null)
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
            var first = passes["initial"];
            var hits = first.Count(r => r.RelevantFileInTop5);
            var report = new RetrievalReport(start, tasks.Count, RecallAt5.Depth, hits,
                Math.Round((decimal)hits / tasks.Count, 4), first);
            await new ReportWriter(output).WriteAsync(report, Path.Combine(output, "retrieval.json"));
            var metadata = new
            {
                database = await db.Database.SqlQueryRaw<string>(
                    "SELECT version() AS \"Value\"").SingleAsync(),
                extensions = await db.Database.SqlQueryRaw<string>(
                    "SELECT extname || '=' || extversion FROM pg_extension ORDER BY extname").ToListAsync(),
                embedding = new DeterministicEmbeddingAdapter(RepoPilotDbContext.EmbeddingDimensions).ModelId,
                new RetrievalOptions().RrfK,
                builds,
                taskIds = tasks.Select(t => t.Id),
                milliseconds = timings,
                rankings = passes.ToDictionary(p => p.Key, p => p.Value.Select(r => r.TopPaths)),
            };
            await File.WriteAllTextAsync(Path.Combine(output, "replay.json"), JsonSerializer.Serialize(metadata, options));
        }

        foreach (var rows in passes.Values)
        {
            for (int i = 0; i < tasks.Count; i++)
            {
                Assert.Equal(passes["initial"][i].TopPaths, rows[i].TopPaths);
            }
            Assert.Equal(passes["initial"].Select(row => row.RelevantFileInTop5),
                rows.Select(row => row.RelevantFileInTop5));
        }
    }
}
