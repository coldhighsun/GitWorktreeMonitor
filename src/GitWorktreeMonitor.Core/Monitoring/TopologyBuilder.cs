using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Git;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>A commit the fork tree must keep: a worktree HEAD or the base branch tip.</summary>
public sealed record TopologyTip(string Sha, string? WorktreeId, bool IsBase);

/// <summary>A node of the fork tree.</summary>
/// <param name="Sha">Commit id.</param>
/// <param name="Subject">Commit subject.</param>
/// <param name="CommitsFromParent">Commits between this node and its parent; 0 for a root.</param>
/// <param name="WorktreeIds">Worktrees whose HEAD is this commit.</param>
/// <param name="IsBaseHead">Whether this is the tip of the base branch.</param>
/// <param name="IsOnTrunk">Whether it lies on the base branch trunk.</param>
/// <param name="MergedFrom">Commits merged in within this segment.</param>
/// <param name="Commits">Commits of the segment up to but excluding the parent, newest (this node) first; empty for a root.</param>
/// <param name="Children">Child nodes.</param>
public sealed record TopologyNode(
    string Sha, string Subject, int CommitsFromParent, IReadOnlyList<string> WorktreeIds,
    bool IsBaseHead, bool IsOnTrunk, IReadOnlyList<string> MergedFrom, IReadOnlyList<CommitInfo> Commits,
    IReadOnlyList<TopologyNode> Children);

/// <summary>Fork tree of a repository.</summary>
/// <param name="Roots">Tree roots.</param>
/// <param name="UnrelatedWorktreeIds">Worktrees sharing no history with the base branch, or beyond the lookback limit.</param>
public sealed record Topology(IReadOnlyList<TopologyNode> Roots, IReadOnlyList<string> UnrelatedWorktreeIds);

/// <summary>Builds a tree of only tips and fork points along first-parent chains.</summary>
public static class TopologyBuilder
{
    /// <summary>Builds the fork tree.</summary>
    public static Topology Build(IReadOnlyList<CommitNode> commits, IReadOnlyList<TopologyTip> tips)
    {
        var map = new Dictionary<string, CommitNode>();
        foreach (var commit in commits)
            map[commit.Sha] = commit;

        var visited = new HashSet<string>();
        var children = new Dictionary<string, List<string>>();
        var roots = new List<string>();
        var unloaded = new List<string>();

        foreach (var tip in tips.OrderByDescending(t => t.IsBase))
        {
            if (!map.ContainsKey(tip.Sha))
            {
                if (tip.WorktreeId is not null)
                    unloaded.Add(tip.WorktreeId);
                continue;
            }

            var current = tip.Sha;
            while (visited.Add(current))
            {
                var parent = map[current].Parents.FirstOrDefault();
                if (parent is null || !map.ContainsKey(parent))
                {
                    roots.Add(current);
                    break;
                }

                if (!children.TryGetValue(parent, out var list))
                    children[parent] = list = [];
                list.Add(current);
                current = parent;
            }
        }

        var worktrees = tips
            .Where(t => t.WorktreeId is not null)
            .ToLookup(t => t.Sha, t => t.WorktreeId!);
        var baseSha = tips.FirstOrDefault(t => t.IsBase && map.ContainsKey(t.Sha))?.Sha;
        var trunk = new HashSet<string>();
        for (var sha = baseSha; sha is not null && map.ContainsKey(sha) && trunk.Add(sha); sha = map[sha].Parents.FirstOrDefault())
        {
        }

        var tipShas = tips.Select(t => t.Sha).ToHashSet();
        bool IsKept(string sha) => tipShas.Contains(sha) || (children.TryGetValue(sha, out var c) && c.Count > 1);

        // Follow the single chain to the next kept commit, collecting the commits passed and what was merged along the way
        (string Sha, List<CommitInfo> Commits, List<string> Merged) Descend(string start)
        {
            var commits = new List<CommitInfo>();
            var merged = new List<string>();
            var sha = start;
            while (true)
            {
                var commit = map[sha];
                commits.Add(new CommitInfo(sha, commit.Subject, commit.Time));
                merged.AddRange(commit.Parents.Skip(1).Where(visited.Contains));
                if (IsKept(sha))
                {
                    commits.Reverse();
                    return (sha, commits, merged);
                }

                sha = children[sha][0];
            }
        }

        TopologyNode Node(string sha, List<CommitInfo> commits, List<string> merged)
        {
            var nodes = children.GetValueOrDefault(sha, [])
                .Select(Descend)
                .Select(next => Node(next.Sha, next.Commits, next.Merged))
                .OrderByDescending(n => n.IsOnTrunk)
                .ThenByDescending(n => map[n.Sha].Time)
                .ToList();
            return new TopologyNode(
                sha, map[sha].Subject, commits.Count, worktrees[sha].ToList(), sha == baseSha, trunk.Contains(sha),
                merged, commits, nodes);
        }

        var trees = roots.Select(root =>
        {
            var first = Descend(root);
            // Commits compressed away below a root are not listed, count no distance and record no merges
            return Node(first.Sha, [], map[first.Sha].Parents.Skip(1).Where(visited.Contains).ToList());
        }).ToList();

        if (baseSha is null)
            return new Topology(trees, unloaded);

        var main = trees.Where(t => t.IsOnTrunk).ToList();
        var unrelated = trees.Where(t => !t.IsOnTrunk).SelectMany(AllWorktrees).Concat(unloaded).ToList();
        return new Topology(main, unrelated);
    }

    private static IEnumerable<string> AllWorktrees(TopologyNode node) =>
        node.WorktreeIds.Concat(node.Children.SelectMany(AllWorktrees));
}
