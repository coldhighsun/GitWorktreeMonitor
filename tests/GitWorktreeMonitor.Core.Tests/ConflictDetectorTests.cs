using GitWorktreeMonitor.Core.Monitoring;
using static GitWorktreeMonitor.Core.Tests.Snapshots;

namespace GitWorktreeMonitor.Core.Tests;

public class ConflictDetectorTests
{
    [Fact]
    public void Overlap_TwoWorktrees()
    {
        var overlaps = ConflictDetector.Find(
        [
            Worktree("a", files: [File("z.cs"), File("shared.cs"), File("only-a")]),
            Worktree("b", sinceBase: [File("shared.cs"), File("z.cs")]),
        ]);

        Assert.Equal(["shared.cs", "z.cs"], overlaps.Select(o => o.Path));
        Assert.Equal(["a", "b"], overlaps[0].WorktreeIds);
    }

    [Fact]
    public void Overlap_SameWorktreeInBothListsCountsOnce() =>
        Assert.Empty(ConflictDetector.Find([Worktree("a", files: [File("x")], sinceBase: [File("x")])]));
}
