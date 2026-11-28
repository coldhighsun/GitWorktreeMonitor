using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;

namespace GitWorktreeMonitor.Core.Tests;

internal static class Snapshots
{
    public static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public static FileChange File(string path, string fingerprint = "1") =>
        new(path, null, ChangeKind.Modified, 1, 0, false, fingerprint);

    public static WorktreeSnapshot Worktree(
        string id, string? branch = "main", string head = "aaaaaaaaaa", int headMinutes = 0, string? error = null,
        bool missing = false, FileChange[]? files = null, FileChange[]? sinceBase = null) =>
        new(id, "/r/" + id, id, branch, head, id == "main", missing, 0, 0,
            new CommitInfo(head, "subject " + head, T0.AddMinutes(headMinutes)),
            files ?? [], sinceBase ?? [], 0, null, false, error is null ? null : UiText.Raw(error));

    public static RepositorySnapshot Repo(params WorktreeSnapshot[] worktrees) =>
        new("repo", "repo", "/r", "main", worktrees, ConflictDetector.Find(worktrees), new Ruler([], [], [], [], []), null);
}
