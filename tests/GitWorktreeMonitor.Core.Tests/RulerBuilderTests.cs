using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;
using GitWorktreeMonitor.Git;

namespace GitWorktreeMonitor.Core.Tests;

public class RulerBuilderTests
{
    private readonly List<CommitNode> _commits = [];
    private readonly List<WorktreeSnapshot> _worktrees = [];

    // Appends a linear run of commits: parent -> shas[0] -> shas[1] -> ...
    private void Chain(string? parent, params string[] shas)
    {
        foreach (var sha in shas)
        {
            _commits.Add(new CommitNode(sha, parent is null ? [] : [parent], "subject " + sha, DateTimeOffset.UnixEpoch.AddMinutes(_commits.Count)));
            parent = sha;
        }
    }

    private void Worktree(string id, string head, int? ahead = 0, int? behind = 0, string? branch = null) =>
        _worktrees.Add(Snapshots.Worktree(id, branch ?? id, head) with { Ahead = ahead, Behind = behind });

    private Ruler Build(string baseHead = "B", string? baseBranch = "main")
    {
        var tips = _worktrees
            .Where(w => w.HeadSha is not null)
            .Select(w => new TopologyTip(w.HeadSha!, w.Id, false))
            .ToList();
        if (baseBranch is not null)
            tips.Insert(0, new TopologyTip(baseHead, null, true));
        return RulerBuilder.Build(TopologyBuilder.Build(_commits, tips), _worktrees, baseBranch);
    }

    private static Lane LaneOf(Ruler ruler, string worktreeId) => ruler.Lanes.Single(l => l.WorktreeIds.Contains(worktreeId));

    [Fact]
    public void Relations_FollowAheadAndBehind()
    {
        Chain(null, "r", "old", "m", "B");
        Chain("B", "f1");
        Chain("m", "d1", "d2");
        Worktree("ff", "f1", ahead: 1, behind: 0);
        Worktree("diverged", "d2", ahead: 2, behind: 1);
        Worktree("synced", "B");
        Worktree("stale", "old", ahead: 0, behind: 2);

        var ruler = Build();

        Assert.Equal(BaseRelation.FastForward, LaneOf(ruler, "ff").Relation);
        Assert.Equal(BaseRelation.Diverged, LaneOf(ruler, "diverged").Relation);
        Assert.Equal(BaseRelation.Synced, LaneOf(ruler, "synced").Relation);
        Assert.Equal(BaseRelation.Behind, LaneOf(ruler, "stale").Relation);
        Assert.Equal(2, LaneOf(ruler, "diverged").Ahead);
        Assert.Equal(1, LaneOf(ruler, "diverged").Behind);
    }

    [Fact]
    public void UnknownCounts_HaveNoRelation()
    {
        Chain(null, "r", "B");
        Worktree("gone", "r", ahead: null, behind: null);

        Assert.Null(LaneOf(Build(), "gone").Relation);
    }

    [Fact]
    public void Stops_RunFromOldestForkToTip()
    {
        Chain(null, "old", "a", "m1", "b", "m2", "m3", "B");
        Chain("a", "x");
        Chain("b", "y1", "y2");
        Worktree("x", "x", ahead: 1, behind: 5);
        Worktree("y", "y2", ahead: 2, behind: 3);

        var ruler = Build();

        Assert.Equal([new RulerStop("a", 5), new RulerStop("b", 3), new RulerStop("B", 0)], ruler.Stops);
        Assert.Equal(["B", "m3", "m2", "b", "m1"], ruler.BaseCommits.Select(c => c.Sha));
        Assert.Equal("b", LaneOf(ruler, "y").ForkSha);
        Assert.Equal(["y2", "y1"], LaneOf(ruler, "y").Commits.Select(c => c.Sha));
        // Newest fork first
        Assert.Equal(["y2", "x"], ruler.Lanes.Select(l => l.Sha));
    }

    [Fact]
    public void WorktreeOnTrunk_ForksAtItsOwnHead()
    {
        Chain(null, "r", "old", "B");
        Worktree("stale", "old", behind: 1);

        var lane = LaneOf(Build(), "stale");

        Assert.Equal("old", lane.ForkSha);
        Assert.Empty(lane.Commits);
    }

    [Fact]
    public void SameHead_SharesLane()
    {
        Chain(null, "r", "B");
        Chain("B", "f");
        Worktree("one", "f", ahead: 1);
        Worktree("two", "f", ahead: 1);

        Assert.Equal(["one", "two"], Assert.Single(Build().Lanes).WorktreeIds);
    }

    [Fact]
    public void BaseBranchWorktreeAtTip_BelongsToBaseRow()
    {
        Chain(null, "r", "B");
        Worktree("root", "B", branch: "main");
        Worktree("fresh", "B");

        var ruler = Build();

        Assert.Equal(["root"], ruler.BaseWorktreeIds);
        Assert.Equal(["fresh"], Assert.Single(ruler.Lanes).WorktreeIds);
    }

    [Fact]
    public void BaseWithoutWorktree_StillHasTip()
    {
        Chain(null, "r", "B");

        var ruler = Build();

        Assert.Equal([new RulerStop("B", 0)], ruler.Stops);
        Assert.Empty(ruler.Lanes);
        Assert.Empty(ruler.BaseWorktreeIds);
    }

    [Fact]
    public void StackedLanes_FollowTheirParentAndListAllOwnCommits()
    {
        Chain(null, "r", "a", "B");
        Chain("a", "l1", "L");
        Chain("L", "u1");
        Chain("r", "z");
        Worktree("z", "z", ahead: 1, behind: 2);
        Worktree("ui", "u1", ahead: 3, behind: 1);
        Worktree("login", "L", ahead: 2, behind: 1);

        var ruler = Build();

        Assert.Equal(["L", "u1", "z"], ruler.Lanes.Select(l => l.Sha));
        Assert.Null(LaneOf(ruler, "login").StackedOnSha);
        var stacked = LaneOf(ruler, "ui");
        Assert.Equal("L", stacked.StackedOnSha);
        Assert.Equal("a", stacked.ForkSha);
        Assert.Equal(["u1", "L", "l1"], stacked.Commits.Select(c => c.Sha));
    }

    [Fact]
    public void SharedCommitsWithoutWorktree_AreNotAStack()
    {
        Chain(null, "r", "B");
        Chain("r", "s");
        Chain("s", "x");
        Chain("s", "y");
        Worktree("x", "x", ahead: 2, behind: 1);
        Worktree("y", "y", ahead: 2, behind: 1);

        var ruler = Build();

        Assert.All(ruler.Lanes, l => Assert.Null(l.StackedOnSha));
        Assert.Equal(["x", "s"], LaneOf(ruler, "x").Commits.Select(c => c.Sha));
    }

    [Fact]
    public void MergeInsideLane_IsRecorded()
    {
        Chain(null, "r", "m", "B");
        Chain("r", "f1");
        _commits.Add(new CommitNode("merge", ["f1", "m"], "merge main", DateTimeOffset.UnixEpoch));
        Worktree("f", "merge", ahead: 2, behind: 1);

        Assert.Equal(["m"], LaneOf(Build(), "f").MergedFrom);
    }

    [Fact]
    public void UnrelatedAndUnbornWorktrees_AreListed()
    {
        Chain(null, "r", "B");
        Chain(null, "other");
        Worktree("orphan", "other");
        _worktrees.Add(Snapshots.Worktree("unborn") with { HeadSha = null });

        var ruler = Build();

        Assert.Empty(ruler.Lanes);
        Assert.Equal(["orphan", "unborn"], ruler.UnrelatedWorktreeIds.Order());
    }

    [Fact]
    public void NoBaseBranch_ListsEveryWorktree()
    {
        Chain(null, "r", "A");
        Worktree("a", "A", ahead: null, behind: null);

        var ruler = Build(baseBranch: null);

        Assert.Empty(ruler.Stops);
        Assert.Empty(ruler.Lanes);
        Assert.Equal(["a"], ruler.UnrelatedWorktreeIds);
    }
}
