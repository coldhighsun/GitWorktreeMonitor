using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;
using GitWorktreeMonitor.Git;

namespace GitWorktreeMonitor.Core.Tests;

public class TopologyBuilderTests
{
    private readonly List<CommitNode> _commits = [];

    // Appends a linear run of commits: parent -> shas[0] -> shas[1] -> ...
    private void Chain(string? parent, params string[] shas)
    {
        foreach (var sha in shas)
        {
            _commits.Add(new CommitNode(sha, parent is null ? [] : [parent], "subject " + sha, DateTimeOffset.UnixEpoch.AddMinutes(_commits.Count)));
            parent = sha;
        }
    }

    private static TopologyNode Child(TopologyNode node, string sha) => node.Children.Single(c => c.Sha == sha);

    [Fact]
    public void NestedForks()
    {
        Chain(null, "old", "d", "t1", "t2", "a", "b1", "b2", "b3", "B");
        Chain("d", "x1", "X");
        Chain("a", "s1", "S");
        Chain("S", "l1", "l2", "L");
        Chain("S", "U");
        Chain("a", "C");

        var topology = TopologyBuilder.Build(_commits,
        [
            new("B", "main", true), new("X", "docs", false), new("L", "login", false),
            new("U", "ui", false), new("C", "crash", false),
        ]);

        var root = Assert.Single(topology.Roots);
        Assert.Equal("d", root.Sha);
        Assert.Equal(0, root.CommitsFromParent);
        Assert.True(root.IsOnTrunk);
        Assert.Equal("a", root.Children[0].Sha);
        Assert.Equal(3, root.Children[0].CommitsFromParent);
        Assert.Equal(2, Child(root, "X").CommitsFromParent);
        Assert.False(Child(root, "X").IsOnTrunk);

        var a = Child(root, "a");
        Assert.Equal(3, a.Children.Count);
        Assert.True(Child(a, "B").IsOnTrunk);
        Assert.True(Child(a, "B").IsBaseHead);
        Assert.Equal(4, Child(a, "B").CommitsFromParent);
        Assert.Equal(1, Child(a, "C").CommitsFromParent);

        var shared = Child(a, "S");
        Assert.Equal(2, shared.CommitsFromParent);
        Assert.Empty(shared.WorktreeIds);
        Assert.Equal(3, Child(shared, "L").CommitsFromParent);
        Assert.Equal(1, Child(shared, "U").CommitsFromParent);
        Assert.Equal(["login"], Child(shared, "L").WorktreeIds);
        Assert.Empty(topology.UnrelatedWorktreeIds);
    }

    [Fact]
    public void Segments_ListCommitsNewestFirst()
    {
        Chain(null, "old", "r", "m1", "B");
        Chain("r", "f1", "f2", "F");

        var topology = TopologyBuilder.Build(_commits, [new("B", "main", true), new("F", "f", false)]);

        var root = Assert.Single(topology.Roots);
        Assert.Empty(root.Commits);
        Assert.Equal(["B", "m1"], Child(root, "B").Commits.Select(c => c.Sha));
        var branch = Child(root, "F");
        Assert.Equal(["F", "f2", "f1"], branch.Commits.Select(c => c.Sha));
        var newest = _commits.Single(c => c.Sha == "F");
        Assert.Equal(new CommitInfo("F", newest.Subject, newest.Time), branch.Commits[0]);
    }

    [Fact]
    public void SameHead_SharesNode()
    {
        Chain(null, "r", "B");

        var topology = TopologyBuilder.Build(_commits, [new("B", null, true), new("B", "one", false), new("B", "two", false)]);

        var root = Assert.Single(topology.Roots);
        Assert.Equal(["one", "two"], root.WorktreeIds);
        Assert.True(root.IsBaseHead);
    }

    [Fact]
    public void BaseWithoutWorktree_StillShown()
    {
        Chain(null, "r", "B");
        Chain("r", "F");

        var topology = TopologyBuilder.Build(_commits, [new("B", null, true), new("F", "f", false)]);

        var root = Assert.Single(topology.Roots);
        Assert.Equal("r", root.Sha);
        Assert.Empty(Child(root, "B").WorktreeIds);
        Assert.True(Child(root, "B").IsBaseHead);
    }

    [Fact]
    public void BranchAtOlderBaseCommit()
    {
        Chain(null, "r", "old", "m", "B");

        var topology = TopologyBuilder.Build(_commits, [new("B", "main", true), new("old", "stale", false)]);

        var root = Assert.Single(topology.Roots);
        Assert.Equal("old", root.Sha);
        Assert.True(root.IsOnTrunk);
        Assert.Equal(["stale"], root.WorktreeIds);
        Assert.Equal(2, Assert.Single(root.Children).CommitsFromParent);
    }

    [Fact]
    public void Merge_RecordsMergedFrom()
    {
        Chain(null, "r");
        Chain("r", "F");
        _commits.Add(new CommitNode("merge", ["r", "F"], "merge F", DateTimeOffset.UnixEpoch));
        Chain("merge", "B");

        var topology = TopologyBuilder.Build(_commits, [new("B", "main", true), new("F", "f", false)]);

        var root = Assert.Single(topology.Roots);
        Assert.Equal(["F"], Child(root, "B").MergedFrom);
    }

    [Fact]
    public void UnrelatedHistory_Listed()
    {
        Chain(null, "r", "B");
        Chain(null, "other", "O");

        var topology = TopologyBuilder.Build(_commits,
            [new("B", "main", true), new("O", "orphan", false), new("notLoaded", "ancient", false)]);

        Assert.Equal("B", Assert.Single(topology.Roots).Sha);
        Assert.Equal(["ancient", "orphan"], topology.UnrelatedWorktreeIds.Order());
    }

    [Fact]
    public void NoBase_AllRoots()
    {
        Chain(null, "r", "A");
        Chain(null, "other", "O");

        var topology = TopologyBuilder.Build(_commits, [new("A", "a", false), new("O", "o", false)]);

        Assert.Equal(2, topology.Roots.Count);
        Assert.Empty(topology.UnrelatedWorktreeIds);
        Assert.All(topology.Roots, r => Assert.False(r.IsOnTrunk));
    }

    [Fact]
    public void NoCommits_Empty()
    {
        var topology = TopologyBuilder.Build([], []);

        Assert.Empty(topology.Roots);
        Assert.Empty(topology.UnrelatedWorktreeIds);
    }
}
