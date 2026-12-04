namespace GitWorktreeMonitor.Contracts;

/// <summary>How a file was changed.</summary>
public enum ChangeKind
{
    /// <summary>Added.</summary>
    Added,

    /// <summary>Modified.</summary>
    Modified,

    /// <summary>Deleted.</summary>
    Deleted,

    /// <summary>Renamed.</summary>
    Renamed,

    /// <summary>Untracked.</summary>
    Untracked,

    /// <summary>Merge conflict.</summary>
    Conflicted,
}

/// <summary>A changed file.</summary>
/// <param name="Path">Path relative to the worktree root, with forward slashes.</param>
/// <param name="OldPath">Path before a rename.</param>
/// <param name="Kind">Change kind.</param>
/// <param name="Added">Number of added lines.</param>
/// <param name="Removed">Number of removed lines.</param>
/// <param name="IsBinary">Whether the file is binary.</param>
/// <param name="Fingerprint">Content fingerprint; a change means the file was modified again.</param>
public sealed record FileChange(string Path, string? OldPath, ChangeKind Kind, int Added, int Removed, bool IsBinary, string Fingerprint);

/// <summary>Commit summary.</summary>
/// <param name="Sha">Full commit id.</param>
/// <param name="Subject">Commit subject.</param>
/// <param name="Time">Commit time.</param>
public sealed record CommitInfo(string Sha, string Subject, DateTimeOffset Time);

/// <summary>
/// How a local branch compares with its upstream, as of the last fetch (the tool never fetches).
/// </summary>
/// <param name="Upstream">Upstream name, for example <c>origin/main</c>.</param>
/// <param name="Ahead">Local commits the upstream does not have.</param>
/// <param name="Behind">Upstream commits the local branch does not have.</param>
public sealed record RemoteSync(string Upstream, int Ahead, int Behind);

/// <summary>Why a worktree may be removed.</summary>
public enum CleanupHint
{
    /// <summary>Its branch has been merged into the base branch and the worktree has nothing left to keep.</summary>
    Merged,

    /// <summary>The directory is gone and only git's record of it remains.</summary>
    Missing,
}

/// <summary>State of a worktree at one point in time.</summary>
/// <param name="Id">Stable identifier derived from the path.</param>
/// <param name="Path">Absolute path.</param>
/// <param name="Name">Directory name.</param>
/// <param name="Branch">Branch name; null when detached.</param>
/// <param name="HeadSha">HEAD commit id; null before the first commit.</param>
/// <param name="IsMain">Whether this is the main worktree.</param>
/// <param name="IsMissing">Whether the directory is missing.</param>
/// <param name="Ahead">Commits ahead of the base branch.</param>
/// <param name="Behind">Commits behind the base branch.</param>
/// <param name="Head">HEAD commit.</param>
/// <param name="Uncommitted">Changes relative to HEAD.</param>
/// <param name="SinceBase">Changes relative to the fork point from the base branch.</param>
/// <param name="OmittedFiles">Number of files left out because there are too many.</param>
/// <param name="LastActivity">Time of the last activity.</param>
/// <param name="IsActive">Whether it changed recently.</param>
/// <param name="Error">Why reading it failed.</param>
/// <param name="Remote">Comparison of the branch with its upstream; null without an upstream.</param>
/// <param name="IsLocked">Whether <c>git worktree lock</c> protects it from removal.</param>
/// <param name="BranchAdvanced">
/// Whether the branch has moved since it was created, according to its reflog; false also when that cannot be told.
/// Only read for branches that are not ahead of the base branch.
/// </param>
/// <param name="Cleanup">Why it may be removed; null when it should be kept.</param>
/// <param name="BaseBranch">
/// The base branch its comparisons use; null on a repository without a base branch.
/// It is the repository base branch unless <paramref name="BaseOverride"/> is usable.
/// </param>
/// <param name="BaseOverride">The base branch chosen for this worktree alone; null when it follows the repository.</param>
public sealed record WorktreeSnapshot(
    string Id, string Path, string Name, string? Branch, string? HeadSha, bool IsMain, bool IsMissing,
    int? Ahead, int? Behind, CommitInfo? Head,
    IReadOnlyList<FileChange> Uncommitted, IReadOnlyList<FileChange> SinceBase,
    int OmittedFiles, DateTimeOffset? LastActivity, bool IsActive, UiText? Error, RemoteSync? Remote = null,
    bool IsLocked = false, bool BranchAdvanced = false, CleanupHint? Cleanup = null,
    string? BaseBranch = null, string? BaseOverride = null);

/// <summary>How closely the changes of several worktrees to one file touch each other.</summary>
public enum OverlapLevel
{
    /// <summary>Not compared line by line, so a conflict cannot be ruled out.</summary>
    Unknown,

    /// <summary>The same file, but the changed lines do not touch; merging usually works.</summary>
    SameFile,

    /// <summary>Changed lines overlap or touch, so merging will very likely conflict.</summary>
    SameRegion,
}

/// <summary>A path changed by more than one worktree.</summary>
/// <param name="Path">Relative path.</param>
/// <param name="WorktreeIds">Worktrees that changed it.</param>
/// <param name="Level">How closely their changes touch, as the worst case among the worktrees.</param>
/// <param name="Levels">
/// The same for each worktree on its own, by worktree id: whether its changes touch those of at least one other.
/// Null when the lines were not compared.
/// </param>
/// <param name="Touching">
/// For each worktree, the ids of the others whose changed lines touch its own; only worktrees that touch another are listed.
/// Null when the lines were not compared.
/// </param>
public sealed record Overlap(
    string Path, IReadOnlyList<string> WorktreeIds, OverlapLevel Level = OverlapLevel.Unknown,
    IReadOnlyDictionary<string, OverlapLevel>? Levels = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Touching = null);

/// <summary>How a worktree HEAD relates to the base branch.</summary>
public enum BaseRelation
{
    /// <summary>Neither ahead nor behind.</summary>
    Synced,

    /// <summary>Only ahead, so the base branch can fast-forward to it.</summary>
    FastForward,

    /// <summary>Both ahead and behind, so it needs a rebase.</summary>
    Diverged,

    /// <summary>Only behind: already contained in the base branch.</summary>
    Behind,
}

/// <summary>A position on the base branch axis: its tip or a commit that lanes fork from.</summary>
/// <param name="Sha">Commit id.</param>
/// <param name="CommitsToTip">First-parent commits between this position and the tip of the base branch.</param>
public sealed record RulerStop(string Sha, int CommitsToTip);

/// <summary>A row of the ruler: the worktrees sharing one HEAD.</summary>
/// <param name="Sha">HEAD commit id.</param>
/// <param name="WorktreeIds">Worktrees whose HEAD is this commit.</param>
/// <param name="ForkSha">Stop where the lane leaves the base branch; equals <paramref name="Sha"/> when HEAD is on it.</param>
/// <param name="Commits">First-parent commits from HEAD down to but excluding the fork, newest first.</param>
/// <param name="MergedFrom">Commits merged in along the lane.</param>
/// <param name="StackedOnSha">HEAD of the nearest other lane this one is built on.</param>
/// <param name="Ahead">Commits ahead of the base branch.</param>
/// <param name="Behind">Commits behind the base branch.</param>
/// <param name="Relation">Relation to the base branch; null when the counts are unknown.</param>
public sealed record Lane(
    string Sha, IReadOnlyList<string> WorktreeIds, string ForkSha, IReadOnlyList<CommitInfo> Commits,
    IReadOnlyList<string> MergedFrom, string? StackedOnSha, int? Ahead, int? Behind, BaseRelation? Relation);

/// <summary>Linear relation between the base branch and the worktrees.</summary>
/// <param name="BaseWorktreeIds">Worktrees that have the base branch checked out at its tip.</param>
/// <param name="Stops">Positions on the base branch, oldest first and the tip last; empty without a base branch.</param>
/// <param name="BaseCommits">Base branch commits after the oldest stop, newest first.</param>
/// <param name="Lanes">Rows ordered from the newest fork to the oldest; stacked lanes follow the lane they build on.</param>
/// <param name="UnrelatedWorktreeIds">Worktrees that cannot be placed: no commit, no shared history, no base branch, or beyond the lookback limit.</param>
public sealed record Ruler(
    IReadOnlyList<string> BaseWorktreeIds, IReadOnlyList<RulerStop> Stops, IReadOnlyList<CommitInfo> BaseCommits,
    IReadOnlyList<Lane> Lanes, IReadOnlyList<string> UnrelatedWorktreeIds);

/// <summary>Repository snapshot.</summary>
/// <param name="Id">Repository identifier.</param>
/// <param name="Name">Repository name.</param>
/// <param name="Path">Main worktree path, or the git directory for a bare repository.</param>
/// <param name="BaseBranch">Effective base branch.</param>
/// <param name="Worktrees">All worktrees.</param>
/// <param name="Overlaps">Overlapping changes.</param>
/// <param name="Ruler">Linear relation to the base branch.</param>
/// <param name="Error">Repository-level error.</param>
/// <param name="BaseRemote">Comparison of the base branch with its upstream; null without an upstream.</param>
public sealed record RepositorySnapshot(
    string Id, string Name, string Path, string? BaseBranch,
    IReadOnlyList<WorktreeSnapshot> Worktrees, IReadOnlyList<Overlap> Overlaps, Ruler Ruler, UiText? Error,
    RemoteSync? BaseRemote = null);
