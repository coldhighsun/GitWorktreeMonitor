using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Lays the fork tree out along the base branch.</summary>
public static class RulerBuilder
{
    /// <summary>Builds the ruler.</summary>
    /// <param name="topology">Fork tree of the current worktree HEADs and the base branch tip.</param>
    /// <param name="worktrees">Current worktree states, which supply branches and ahead/behind counts.</param>
    /// <param name="baseBranch">Effective base branch.</param>
    public static Ruler Build(Topology topology, IReadOnlyList<WorktreeSnapshot> worktrees, string? baseBranch)
    {
        var trunk = new List<TopologyNode>();
        for (var node = topology.Roots.FirstOrDefault(r => r.IsOnTrunk); node is not null; node = node.Children.FirstOrDefault(c => c.IsOnTrunk))
            trunk.Add(node);

        // Without a base branch tip there is no axis to place anything on
        if (baseBranch is null || trunk.Count == 0)
            return new Ruler([], [], [], [], worktrees.Select(w => w.Id).ToList());

        var byId = worktrees.ToDictionary(w => w.Id);
        var baseWorktrees = trunk[^1].WorktreeIds
            .Where(id => byId.TryGetValue(id, out var w) && w.Branch == baseBranch)
            .ToList();

        var lanes = new List<Lane>();
        var stops = new List<RulerStop>();
        var baseCommits = new List<CommitInfo>();
        var distance = 0;

        void Add(TopologyNode node, IReadOnlyList<string> ids, string fork, IReadOnlyList<CommitInfo> commits,
            IReadOnlyList<string> merged, string? stackedOn)
        {
            var counted = ids
                .Select(id => byId.GetValueOrDefault(id))
                .FirstOrDefault(w => w is { Ahead: not null, Behind: not null });
            lanes.Add(new Lane(
                node.Sha, ids, fork, commits, merged, stackedOn,
                counted?.Ahead, counted?.Behind, Relation(counted?.Ahead, counted?.Behind)));
        }

        // Depth first, parents before children, so a stacked lane follows the one it builds on
        void Walk(TopologyNode node, string fork, IReadOnlyList<CommitInfo> below, IReadOnlyList<string> mergedBelow, string? stackedOn)
        {
            List<CommitInfo> commits = [.. node.Commits, .. below];
            List<string> merged = [.. mergedBelow, .. node.MergedFrom];
            if (node.WorktreeIds.Count > 0)
            {
                Add(node, node.WorktreeIds, fork, commits, merged, stackedOn);
                stackedOn = node.Sha;
            }

            foreach (var child in node.Children)
                Walk(child, fork, commits, merged, stackedOn);
        }

        // From the tip down, which puts the newest forks first
        for (var i = trunk.Count - 1; i >= 0; i--)
        {
            var node = trunk[i];
            stops.Add(new RulerStop(node.Sha, distance));
            distance += node.CommitsFromParent;
            baseCommits.AddRange(node.Commits);

            foreach (var side in node.Children.Where(c => !c.IsOnTrunk))
                Walk(side, node.Sha, [], [], null);

            var ids = node.WorktreeIds.Except(baseWorktrees).ToList();
            if (ids.Count > 0)
                Add(node, ids, node.Sha, [], [], null);
        }

        stops.Reverse();
        var unborn = worktrees.Where(w => w.HeadSha is null).Select(w => w.Id);
        return new Ruler(baseWorktrees, stops, baseCommits, lanes, [.. topology.UnrelatedWorktreeIds, .. unborn]);
    }

    private static BaseRelation? Relation(int? ahead, int? behind) => (ahead, behind) switch
    {
        (null, _) or (_, null) => null,
        (0, 0) => BaseRelation.Synced,
        (_, 0) => BaseRelation.FastForward,
        (0, _) => BaseRelation.Behind,
        _ => BaseRelation.Diverged,
    };
}
