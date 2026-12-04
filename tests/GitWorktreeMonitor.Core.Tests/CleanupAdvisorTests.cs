using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;

namespace GitWorktreeMonitor.Core.Tests;

public class CleanupAdvisorTests
{
    // A linked worktree whose branch moved on and is now fully contained in main
    private static WorktreeSnapshot Merged() =>
        Snapshots.Worktree("wt", "feat/a") with { Ahead = 0, Behind = 2, BranchAdvanced = true };

    [Fact]
    public void Advise_MergedCleanInactiveBranch_ReturnsMerged()
    {
        Assert.Equal(CleanupHint.Merged, CleanupAdvisor.Advise(Merged(), "main"));
    }

    [Fact]
    public void Advise_BranchStillAtItsCreationCommit_ReturnsNull()
    {
        // A freshly added worktree looks the same as a merged one while the base branch moves on
        var fresh = Merged() with { BranchAdvanced = false };

        Assert.Null(CleanupAdvisor.Advise(fresh, "main"));
    }

    [Fact]
    public void Advise_BranchWithOwnCommits_ReturnsNull()
    {
        Assert.Null(CleanupAdvisor.Advise(Merged() with { Ahead = 1 }, "main"));
        Assert.Null(CleanupAdvisor.Advise(Merged() with { Ahead = null }, "main"));
    }

    [Fact]
    public void Advise_UncommittedChangesOrOmittedFiles_ReturnsNull()
    {
        Assert.Null(CleanupAdvisor.Advise(Merged() with { Uncommitted = [Snapshots.File("a.txt")] }, "main"));
        Assert.Null(CleanupAdvisor.Advise(Merged() with { OmittedFiles = 3 }, "main"));
    }

    [Fact]
    public void Advise_ActiveLockedMainOrBrokenWorktree_ReturnsNull()
    {
        Assert.Null(CleanupAdvisor.Advise(Merged() with { IsActive = true }, "main"));
        Assert.Null(CleanupAdvisor.Advise(Merged() with { IsLocked = true }, "main"));
        Assert.Null(CleanupAdvisor.Advise(Merged() with { IsMain = true }, "main"));
        Assert.Null(CleanupAdvisor.Advise(Merged() with { Error = UiText.Raw("boom") }, "main"));
    }

    [Fact]
    public void Advise_DetachedHeadOrNoBaseBranch_ReturnsNull()
    {
        Assert.Null(CleanupAdvisor.Advise(Merged() with { Branch = null }, "main"));
        Assert.Null(CleanupAdvisor.Advise(Merged(), null));
    }

    [Theory]
    [InlineData("main", "main")]
    [InlineData("main", "origin/main")]
    [InlineData("release/1.0", "origin/release/1.0")]
    public void Advise_WorktreeOnTheBaseBranch_ReturnsNull(string branch, string baseBranch)
    {
        Assert.Null(CleanupAdvisor.Advise(Merged() with { Branch = branch }, baseBranch));
    }

    [Fact]
    public void Advise_BranchNameEndingLikeTheBase_IsStillMerged()
    {
        // Only a whole path segment counts: "domain" ends with "main" but is a different branch
        Assert.Equal(CleanupHint.Merged, CleanupAdvisor.Advise(Merged() with { Branch = "main2" }, "origin/main"));
        Assert.Equal(CleanupHint.Merged, CleanupAdvisor.Advise(Merged() with { Branch = "domain" }, "origin/main"));
    }

    [Fact]
    public void Advise_MissingDirectory_ReturnsMissingUnlessMainOrLocked()
    {
        var missing = Snapshots.Worktree("wt", "feat/a", missing: true);

        Assert.Equal(CleanupHint.Missing, CleanupAdvisor.Advise(missing, "main"));
        Assert.Equal(CleanupHint.Missing, CleanupAdvisor.Advise(missing, null));
        Assert.Null(CleanupAdvisor.Advise(missing with { IsLocked = true }, "main"));
        Assert.Null(CleanupAdvisor.Advise(missing with { IsMain = true }, "main"));
    }
}
