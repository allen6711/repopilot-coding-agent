using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using RepoPilot.Api.Hosting;
using RepoPilot.Domain.Entities;
using RepoPilot.Evals.Modes;
using RepoPilot.Evals.Tasks;
using RepoPilot.IntegrationTests.Evals;
using RepoPilot.IntegrationTests.Infrastructure;
using Xunit;

namespace RepoPilot.IntegrationTests.Contracts;

public sealed class SeededCatalogTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [RequiresDockerFact]
    public async Task ApiAndEvaluationAgreeOnEveryTaskBeforeExecution()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:RepoPilot", postgres.ConnectionString);
            builder.UseSetting("RepoPilot:Workspace:Root", Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            builder.UseSetting("RepoPilot:Workspace:FixturesRoot", CommittedArtifacts.FixturesDirectory);
            builder.UseSetting("RepoPilot:Evaluation:TasksDirectory", CommittedArtifacts.TasksDirectory);
            // Stop at the queue boundary. No provider or filesystem action belongs in this test.
            builder.ConfigureServices(services =>
                services.Remove(services.Single(d => d.ImplementationType == typeof(RunExecutionService))));
        });
        using var client = factory.CreateClient();
        await using var db = postgres.CreateContext();
        var tasks = await new EvaluationTaskLoader(CommittedArtifacts.TasksDirectory).LoadAsync();
        Assert.Equal(30, tasks.Count);
        foreach (var group in tasks.GroupBy(t => t.RepositorySlug))
        {
            using var registration = await client.PostAsJsonAsync("/api/repositories", new { slug = group.Key });
            Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
            var fixture = (await registration.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            using var index = await client.PostAsync($"/api/repositories/{fixture}/index", null);
            Assert.Equal(HttpStatusCode.Accepted, index.StatusCode);
            foreach (var task in group)
            {
                var expected = BaselineMode.RunFor(task, fixture, Guid.NewGuid(), EvaluationMode.ToolEnabled);
                foreach (var description in new[] { null, $" {task.Description} " })
                {
                    using var response = await client.PostAsJsonAsync("/api/runs", new
                    {
                        repositoryId = fixture, seededTaskId = task.Id, taskDescription = description,
                    });
                    Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
                    var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
                    var run = await db.Runs.SingleAsync(r => r.Id == id);
                    Assert.Equal(expected.RepositoryId, run.RepositoryId);
                    Assert.Equal(expected.TaskDescription, run.TaskDescription);
                    Assert.Equal(expected.VerifyCommandName, run.VerifyCommandName);
                    Assert.Equal(expected.SeededTaskId, run.SeededTaskId);
                    Assert.Equal(ApprovalMode.Interactive, run.ApprovalMode);
                    Assert.Null(run.EvaluationRunId);
                }
            }
        }
    }
}
