using GitWorktreeMonitor.Core.Monitoring;

namespace GitWorktreeMonitor.Core.Tests;

public class WorktreeRouterTests
{
    private static string P(params string[] parts) => Path.Combine([Path.GetTempPath(), .. parts]);

    private static readonly (string, string)[] Worktrees =
    [
        ("main", P("repo")),
        ("nested", P("repo", ".claude", "worktrees", "x")),
        ("other", P("repo-2")),
    ];

    [Fact]
    public void Router_PrefersNestedWorktree()
    {
        Assert.Equal("nested", WorktreeRouter.Resolve(P("repo", ".claude", "worktrees", "x", "a.cs"), Worktrees));
        Assert.Equal("main", WorktreeRouter.Resolve(P("repo", "src", "a.cs"), Worktrees));
        Assert.Equal("main", WorktreeRouter.Resolve(P("repo"), Worktrees));
    }

    [Fact]
    public void Router_DoesNotMatchSiblingPrefix()
    {
        Assert.Equal("other", WorktreeRouter.Resolve(P("repo-2", "a"), Worktrees));
        Assert.Null(WorktreeRouter.Resolve(P("repo-3", "a"), Worktrees));
    }

    [Theory]
    [InlineData("node_modules/x/index.js", true)]
    [InlineData("src/bin/Debug/a.dll", true)]
    [InlineData("obj/project.assets.json", true)]
    [InlineData(".git/objects/ab/cdef", true)]
    [InlineData("objects/ab/cdef", false)]
    [InlineData(".git/index", false)]
    [InlineData("src/binary.cs", false)]
    public void Watcher_IgnoresNoise(string relativePath, bool ignored) =>
        Assert.Equal(ignored, ChangeWatcher.IsIgnored(relativePath));
}
