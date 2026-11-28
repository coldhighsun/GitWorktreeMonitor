using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Git;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>分叉树中需要保留的提交：某个 worktree 的 HEAD 或基准分支顶端。</summary>
public sealed record TopologyTip(string Sha, string? WorktreeId, bool IsBase);

/// <summary>按第一父提交链构建只含顶端与分叉点的树。</summary>
public static class TopologyBuilder
{
    /// <summary>构建分叉树。</summary>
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

        // 沿单链走到下一个需要保留的提交，同时收集沿途合并进来的提交
        (string Sha, int Distance, List<string> Merged) Descend(string start, int distance)
        {
            var merged = new List<string>();
            var sha = start;
            while (true)
            {
                merged.AddRange(map[sha].Parents.Skip(1).Where(visited.Contains));
                if (IsKept(sha))
                    return (sha, distance, merged);
                sha = children[sha][0];
                distance++;
            }
        }

        TopologyNode Node(string sha, int distance, List<string> merged)
        {
            var nodes = children.GetValueOrDefault(sha, [])
                .Select(child => Descend(child, 1))
                .Select(next => Node(next.Sha, next.Distance, next.Merged))
                .OrderByDescending(n => n.IsOnTrunk)
                .ThenByDescending(n => map[n.Sha].Time)
                .ToList();
            return new TopologyNode(
                sha, map[sha].Subject, distance, worktrees[sha].ToList(), sha == baseSha, trunk.Contains(sha), merged, nodes);
        }

        var trees = roots.Select(root =>
        {
            var first = Descend(root, 0);
            // 根节点之下被压缩掉的提交不计距离，也不记合并
            return Node(first.Sha, 0, map[first.Sha].Parents.Skip(1).Where(visited.Contains).ToList());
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
