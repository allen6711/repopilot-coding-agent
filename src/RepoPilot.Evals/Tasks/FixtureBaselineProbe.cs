using RepoPilot.Agent.Capabilities;
using RepoPilot.Application.Configuration;
using RepoPilot.Application.Ports;
using RepoPilot.Domain.Entities;
using RepoPilot.Infrastructure.Workspace;
using RepoPilot.Domain.Workspace;
using RepoPilot.Evals.Grading;

namespace RepoPilot.Evals.Tasks;

/// <summary>Run a trusted fixture command on a disposable copy, optionally with grading inputs.</summary>
public sealed class FixtureBaselineProbe(ISandboxRunner sandbox, WorkspaceOptions workspace)
{
    public async Task<TestEvidence> MeasureAsync(
        RepositoryFixture fixture, string commandName, IReadOnlyDictionary<string, string>? replacements,
        CancellationToken ct)
    {
        var allowed = FixtureConfiguration.ReadCommands(fixture.TestConfigJson);

        var command = allowed.FirstOrDefault(
            c => string.Equals(c.Name, commandName, StringComparison.Ordinal))
            ?? throw new CommandNotAllowedException(commandName, allowed.Select(c => c.Name));

        var probePath = Path.Combine(
            Path.GetFullPath(workspace.Root),
            "baselines",
            $"{fixture.Id:N}-{Guid.NewGuid():N}");

        try
        {
            WorkingCopyManager.CopyFixtureTo(fixture.RootPath, probePath, ct);

            var root = WorkspaceRoot.Writable(probePath);
            if (replacements is not null)
            {
                foreach (var (path, text) in replacements)
                {
                    var fullPath = PathGuard.ResolveOrThrow(root, path, AccessIntent.Write);
                    if (!path.EndsWith(".cs", StringComparison.Ordinal) || !File.Exists(fullPath))
                    {
                        throw new EvaluationRefusedException("Grading copies only accept existing C# sources.");
                    }
                    await File.WriteAllTextAsync(fullPath, text, ct);
                }
            }

            var result = await sandbox.RunAsync(
                new SandboxRequest(
                    Image: FixtureConfiguration.ReadSandboxSetting(
                        fixture.TestConfigJson, "image", "alpine:3"),
                    Argv: command.Argv,
                    WorkingCopyPath: probePath,
                    WorkDir: FixtureConfiguration.ReadSandboxSetting(
                        fixture.TestConfigJson, "workdir", "/workspace"),
                    Timeout: TimeSpan.FromSeconds(
                        FixtureConfiguration.ReadSandboxSetting(
                            fixture.TestConfigJson, "timeoutSeconds", 300)),
                    MemoryMegabytes: FixtureConfiguration.ReadSandboxSetting(
                        fixture.TestConfigJson, "memoryMegabytes", 2048),
                    CpuCount: FixtureConfiguration.ReadSandboxSetting(
                        fixture.TestConfigJson, "cpuCount", 2.0),
                    PidsLimit: FixtureConfiguration.ReadSandboxSetting(
                        fixture.TestConfigJson, "pidsLimit", 256)),
                ct);

            return TestEvidence.Parse(result.Passed, result.ExitCode, result.TimedOut, result.Output)
                ?? throw new EvaluationRefusedException(
                    $"No completed test suite for {fixture.Slug}/{command.Name} (exit {result.ExitCode}).");
        }
        finally
        {
            if (Directory.Exists(probePath))
            {
                Directory.Delete(probePath, recursive: true);
            }
        }
    }
}
