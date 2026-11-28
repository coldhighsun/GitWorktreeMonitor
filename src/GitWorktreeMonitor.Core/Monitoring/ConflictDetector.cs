using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>找出被多个 worktree 同时改动的路径（仅文件级）。</summary>
public static class ConflictDetector
{
    /// <summary>返回按路径排序的重叠改动。</summary>
    public static IReadOnlyList<Overlap> Find(IReadOnlyList<WorktreeSnapshot> worktrees) =>
        worktrees
            .SelectMany(w => w.Uncommitted.Concat(w.SinceBase).Select(f => (f.Path, w.Id)).Distinct())
            .GroupBy(x => x.Path, x => x.Id, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new Overlap(g.Key, g.Order(StringComparer.Ordinal).ToList()))
            .ToList();
}
