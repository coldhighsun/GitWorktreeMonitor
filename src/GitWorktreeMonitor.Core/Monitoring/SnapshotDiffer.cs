using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>对比前后两次快照得出时间线条目。</summary>
public static class SnapshotDiffer
{
    /// <summary>首次快照只建立基线，不产生条目。</summary>
    public static IReadOnlyList<ActivityEntry> Diff(RepositorySnapshot? previous, RepositorySnapshot current, DateTimeOffset now)
    {
        if (previous is null)
            return [];

        var entries = new List<ActivityEntry>();
        void Add(WorktreeSnapshot worktree, ActivityKind kind, string detail, string? path = null) =>
            entries.Add(new ActivityEntry(
                Guid.NewGuid().ToString("N"), now, current.Id, worktree.Id, worktree.Name, kind, path, detail));

        var before = previous.Worktrees.ToDictionary(w => w.Id);
        foreach (var worktree in current.Worktrees)
        {
            if (!before.Remove(worktree.Id, out var old))
            {
                Add(worktree, ActivityKind.WorktreeAdded, BranchName(worktree.Branch));
                continue;
            }

            if (Unreadable(old) || Unreadable(worktree))
                continue;

            var branchChanged = old.Branch != worktree.Branch;
            var headChanged = old.HeadSha != worktree.HeadSha;
            if (branchChanged)
            {
                Add(worktree, ActivityKind.BranchSwitched, $"{BranchName(old.Branch)} → {BranchName(worktree.Branch)}");
            }
            else if (headChanged && worktree.Head is { } head)
            {
                var isNew = old.Head is null || head.Time >= old.Head.Time;
                Add(worktree, isNew ? ActivityKind.Committed : ActivityKind.HeadMoved,
                    $"{head.Sha[..Math.Min(7, head.Sha.Length)]} {head.Subject}");
            }

            var oldFiles = old.Uncommitted.ToDictionary(f => f.Path, StringComparer.Ordinal);
            foreach (var file in worktree.Uncommitted)
            {
                var detail = $"+{file.Added} −{file.Removed}";
                if (!oldFiles.Remove(file.Path, out var oldFile))
                    Add(worktree, ActivityKind.FileChanged, detail, file.Path);
                else if (oldFile.Fingerprint != file.Fingerprint)
                    Add(worktree, ActivityKind.FileModified, detail, file.Path);
            }

            // 提交或切换分支后文件离开列表不算撤销；列表被截断时无法判断
            if (headChanged || branchChanged || worktree.OmittedFiles > 0)
                continue;

            foreach (var path in oldFiles.Keys)
                Add(worktree, ActivityKind.FileReverted, "", path);
        }

        foreach (var removed in before.Values)
            Add(removed, ActivityKind.WorktreeRemoved, BranchName(removed.Branch));

        return entries;
    }

    private static bool Unreadable(WorktreeSnapshot worktree) => worktree.IsMissing || worktree.Error is not null;

    private static string BranchName(string? branch) => branch ?? "游离 HEAD";
}
