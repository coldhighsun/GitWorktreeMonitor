using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Finds paths changed by more than one worktree (file level only).</summary>
public static class ConflictDetector
{
    /// <summary>Returns the overlaps ordered by path.</summary>
    public static IReadOnlyList<Overlap> Find(IReadOnlyList<WorktreeSnapshot> worktrees) =>
        worktrees
            .SelectMany(w => w.Uncommitted.Concat(w.SinceBase).Select(f => (f.Path, w.Id)).Distinct())
            .GroupBy(x => x.Path, x => x.Id, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new Overlap(g.Key, g.Order(StringComparer.Ordinal).ToList()))
            .ToList();
}
