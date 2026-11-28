using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Derives timeline entries by comparing two snapshots.</summary>
public static class SnapshotDiffer
{
    private const int BulkThreshold = 20;

    /// <summary>The first snapshot only sets the baseline and yields no entries.</summary>
    public static IReadOnlyList<ActivityEntry> Diff(RepositorySnapshot? previous, RepositorySnapshot current, DateTimeOffset now)
    {
        if (previous is null)
            return [];

        var entries = new List<ActivityEntry>();
        void Add(WorktreeSnapshot worktree, ActivityKind kind, string detail, string? path = null, UiText? text = null) =>
            entries.Add(new ActivityEntry(
                Guid.NewGuid().ToString("N"), now, current.Id, worktree.Id, worktree.Name, kind, path, detail, text));
        void AddBranch(WorktreeSnapshot worktree, ActivityKind kind) =>
            Add(worktree, kind, worktree.Branch ?? "",
                text: worktree.Branch is null ? UiText.Of(TextCodes.ActivityDetached) : null);

        var before = previous.Worktrees.ToDictionary(w => w.Id);
        foreach (var worktree in current.Worktrees)
        {
            if (!before.Remove(worktree.Id, out var old))
            {
                AddBranch(worktree, ActivityKind.WorktreeAdded);
                continue;
            }

            if (Unreadable(old) || Unreadable(worktree))
                continue;

            var branchChanged = old.Branch != worktree.Branch;
            var headChanged = old.HeadSha != worktree.HeadSha;
            if (branchChanged)
            {
                if (old.Branch is { } from && worktree.Branch is { } to)
                    Add(worktree, ActivityKind.BranchSwitched, $"{from} → {to}");
                else
                    Add(worktree, ActivityKind.BranchSwitched, "", text: Switched(old.Branch, worktree.Branch));
            }
            else if (headChanged && worktree.Head is { } head)
            {
                var isNew = old.Head is null || head.Time >= old.Head.Time;
                Add(worktree, isNew ? ActivityKind.Committed : ActivityKind.HeadMoved,
                    $"{head.Sha[..Math.Min(7, head.Sha.Length)]} {head.Subject}");
            }

            var changed = new List<(string Path, string Detail)>();
            var modified = new List<(string Path, string Detail)>();
            var oldFiles = old.Uncommitted.ToDictionary(f => f.Path, StringComparer.Ordinal);
            foreach (var file in worktree.Uncommitted)
            {
                var detail = $"+{file.Added} −{file.Removed}";
                if (!oldFiles.Remove(file.Path, out var oldFile))
                    changed.Add((file.Path, detail));
                else if (oldFile.Fingerprint != file.Fingerprint)
                    modified.Add((file.Path, detail));
            }

            AddFiles(worktree, ActivityKind.FileChanged, changed);
            AddFiles(worktree, ActivityKind.FileModified, modified);

            // Files leaving the list after a commit or branch switch are not reverts; a truncated list cannot tell
            if (headChanged || branchChanged || worktree.OmittedFiles > 0)
                continue;

            AddFiles(worktree, ActivityKind.FileReverted, oldFiles.Keys.Select(path => (path, "")).ToList());
        }

        // Collapse bulk changes such as a dependency install, which would push useful history out of the timeline
        void AddFiles(WorktreeSnapshot worktree, ActivityKind kind, List<(string Path, string Detail)> files)
        {
            if (files.Count > BulkThreshold)
            {
                var examples = files.Select(f => f.Path).Order(StringComparer.Ordinal).Take(3).ToList();
                Add(worktree, kind, "", text: UiText.Of(TextCodes.ActivityBulk, ("count", files.Count)) with { Items = examples });
                return;
            }

            foreach (var (path, detail) in files)
                Add(worktree, kind, detail, path);
        }

        foreach (var removed in before.Values)
            AddBranch(removed, ActivityKind.WorktreeRemoved);

        return entries;
    }

    private static bool Unreadable(WorktreeSnapshot worktree) => worktree.IsMissing || worktree.Error is not null;

    // A side with a detached HEAD has no argument, and the client names it in its language
    private static UiText Switched(string? from, string? to) => UiText.Of(
        TextCodes.ActivityBranchSwitched,
        [.. new (string Name, string? Value)[] { ("from", from), ("to", to) }
            .Where(a => a.Value is not null)
            .Select(a => (a.Name, (object)a.Value!))]);
}
