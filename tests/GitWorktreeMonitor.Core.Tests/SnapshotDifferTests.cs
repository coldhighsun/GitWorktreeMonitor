using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;
using static GitWorktreeMonitor.Core.Tests.Snapshots;

namespace GitWorktreeMonitor.Core.Tests;

public class SnapshotDifferTests
{
    private static IReadOnlyList<ActivityEntry> Diff(RepositorySnapshot? before, RepositorySnapshot after) =>
        SnapshotDiffer.Diff(before, after, T0);

    [Fact]
    public void FirstSnapshot_NoEntries() =>
        Assert.Empty(Diff(null, Repo(Worktree("main", files: [File("a")]))));

    [Fact]
    public void NewThenModifiedThenReverted()
    {
        var clean = Repo(Worktree("main"));
        var first = Repo(Worktree("main", files: [File("a", "1")]));
        var second = Repo(Worktree("main", files: [File("a", "2")]));

        var added = Assert.Single(Diff(clean, first));
        Assert.Equal(ActivityKind.FileChanged, added.Kind);
        Assert.Equal("a", added.Path);
        Assert.Equal("repo", added.RepositoryId);
        Assert.Equal("main", added.WorktreeId);
        Assert.Equal(T0, added.Time);
        Assert.Equal(ActivityKind.FileModified, Assert.Single(Diff(first, second)).Kind);
        Assert.Equal(ActivityKind.FileReverted, Assert.Single(Diff(second, clean)).Kind);
        Assert.Empty(Diff(second, second));
    }

    [Fact]
    public void Commit_RecordsCommittedWithoutReverted()
    {
        var before = Repo(Worktree("main", files: [File("a")]));
        var after = Repo(Worktree("main", head: "bbbbbbbbbb", headMinutes: 1));

        var entry = Assert.Single(Diff(before, after));

        Assert.Equal(ActivityKind.Committed, entry.Kind);
        Assert.Equal("bbbbbbb subject bbbbbbbbbb", entry.Detail);
    }

    [Fact]
    public void Reset_RecordsHeadMoved()
    {
        var before = Repo(Worktree("main", head: "bbbbbbbbbb", headMinutes: 5));
        var after = Repo(Worktree("main", head: "aaaaaaaaaa", headMinutes: 0));

        Assert.Equal(ActivityKind.HeadMoved, Assert.Single(Diff(before, after)).Kind);
    }

    [Fact]
    public void BranchSwitch()
    {
        var before = Repo(Worktree("main", branch: "main"));
        var after = Repo(Worktree("main", branch: null, head: "bbbbbbbbbb", headMinutes: 1));

        var entry = Assert.Single(Diff(before, after));

        Assert.Equal(ActivityKind.BranchSwitched, entry.Kind);
        Assert.Equal("activity.branchSwitched", entry.Text!.Code);
        Assert.Equal("main", entry.Text.Args!["from"]);
        Assert.False(entry.Text.Args.ContainsKey("to"));
    }

    [Fact]
    public void WorktreeAddedAndRemoved()
    {
        var one = Repo(Worktree("main"));
        var two = Repo(Worktree("main"), Worktree("wt", files: [File("a")]));

        Assert.Equal(ActivityKind.WorktreeAdded, Assert.Single(Diff(one, two)).Kind);
        Assert.Equal(ActivityKind.WorktreeRemoved, Assert.Single(Diff(two, one)).Kind);
    }

    [Fact]
    public void BulkChanges_CollapseIntoOneEntryPerKind()
    {
        var many = Enumerable.Range(0, 25).Select(i => File($"deps/{i:D2}.js")).ToArray();
        var clean = Repo(Worktree("main", files: [File("kept")]));
        var installed = Repo(Worktree("main", files: [File("kept", "2"), .. many]));

        var entries = Diff(clean, installed);

        var summary = Assert.Single(entries, e => e.Kind == ActivityKind.FileChanged);
        Assert.Null(summary.Path);
        Assert.Equal("activity.bulk", summary.Text!.Code);
        Assert.Equal("25", summary.Text.Args!["count"]);
        Assert.Equal(["deps/00.js", "deps/01.js", "deps/02.js"], summary.Text.Items);
        Assert.Equal("kept", Assert.Single(entries, e => e.Kind == ActivityKind.FileModified).Path);
        var reverted = Assert.Single(Diff(installed, clean), e => e.Kind == ActivityKind.FileReverted);
        Assert.Null(reverted.Path);
    }

    [Fact]
    public void TwentyChanges_StayIndividual()
    {
        var files = Enumerable.Range(0, 20).Select(i => File($"f{i:D2}")).ToArray();

        Assert.Equal(20, Diff(Repo(Worktree("main")), Repo(Worktree("main", files: files))).Count);
    }

    [Fact]
    public void ErrorSnapshot_NoFileEntries()
    {
        var good = Repo(Worktree("main", files: [File("a")]));
        var broken = Repo(Worktree("main", error: "boom"));
        var missing = Repo(Worktree("main", missing: true));

        Assert.Empty(Diff(good, broken));
        Assert.Empty(Diff(broken, good));
        Assert.Empty(Diff(good, missing));
    }
}
