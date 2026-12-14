using RepoPilot.Domain.Workspace;

namespace RepoPilot.UnitTests.Evals;

/// <summary>
/// Check the location of the author notes and executable controls, then exercise
/// the same read guard used by the agent inside a fixture.
/// </summary>
public sealed class ReferenceSolutionsAreUnreachableTests
{
    [Fact]
    public void ReferenceSolutionsAreCommitted()
    {
        Assert.True(File.Exists(Path.Combine(CommittedTaskSet.RepositoryRoot, "evals", "controls", "v2.json")));
        Assert.True(Directory.Exists(CommittedTaskSet.ReferenceDirectory));

        Assert.NotEmpty(Directory.GetFiles(CommittedTaskSet.ReferenceDirectory, "*.md"));
    }

    [Fact]
    public void TheReferenceDirectoryIsOutsideEveryFixtureRoot()
    {
        var references = new[]
        {
            CommittedTaskSet.ReferenceDirectory,
            Path.Combine(CommittedTaskSet.RepositoryRoot, "evals", "controls"),
        };

        foreach (var fixture in Directory.GetDirectories(CommittedTaskSet.FixturesDirectory))
        {
            var root = Path.GetFullPath(fixture) + Path.DirectorySeparatorChar;

            foreach (var reference in references)
            {
                Assert.False(Path.GetFullPath(reference).StartsWith(root, StringComparison.Ordinal),
                    $"Reference inputs sit inside fixture '{Path.GetFileName(fixture)}'.");
            }
        }
    }

    [Fact]
    public async Task EveryReferenceFileNamedByATaskIsInThatDirectory()
    {
        var tasks = await CommittedTaskSet.LoadAsync();

        foreach (var task in tasks)
        {
            if (task.ReferencePatch is not { } reference)
            {
                continue;
            }

            Assert.StartsWith("_reference/", reference, StringComparison.Ordinal);

            var path = Path.Combine(
                CommittedTaskSet.TasksDirectory,
                reference.Replace('/', Path.DirectorySeparatorChar));

            Assert.True(File.Exists(path), $"Task '{task.Id}' names a reference that is missing.");
        }
    }

    /// <summary>
    /// The guard half. A run resolves paths against its working copy, which is a
    /// copy of a fixture root — so every one of these is a path a task
    /// description could name and none of them resolves.
    /// </summary>
    [Theory]
    [InlineData("../../controls/v2.json")]
    [InlineData("/evals/controls/v2.json")]
    [InlineData("../tasks/_reference/bugfix-null-guard-01.md")]
    [InlineData("../../tasks/_reference/bugfix-null-guard-01.md")]
    [InlineData("src/../../../tasks/_reference/bugfix-null-guard-01.md")]
    [InlineData("..%2Ftasks%2F_reference%2Fbugfix-null-guard-01.md")]
    [InlineData("/evals/tasks/_reference/bugfix-null-guard-01.md")]
    public void NoRunResolvesAPathIntoTheReferenceDirectory(string candidate)
    {
        var fixtureRoot = WorkspaceRoot.ReadOnly(
            Path.Combine(CommittedTaskSet.FixturesDirectory, "sample-dotnet-api"));

        var resolution = PathGuard.Resolve(fixtureRoot, candidate, AccessIntent.Read);

        Assert.False(
            resolution.IsAllowed,
            $"'{candidate}' resolved to {resolution.FullPath}. A reference solution the agent can " +
            "read is not a reference.");
    }
}
