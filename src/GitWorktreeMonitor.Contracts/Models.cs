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
public sealed record WorktreeSnapshot(
    string Id, string Path, string Name, string? Branch, string? HeadSha, bool IsMain, bool IsMissing,
    int? Ahead, int? Behind, CommitInfo? Head,
    IReadOnlyList<FileChange> Uncommitted, IReadOnlyList<FileChange> SinceBase,
    int OmittedFiles, DateTimeOffset? LastActivity, bool IsActive, UiText? Error);

/// <summary>A path changed by more than one worktree.</summary>
/// <param name="Path">Relative path.</param>
/// <param name="WorktreeIds">Worktrees that changed it.</param>
public sealed record Overlap(string Path, IReadOnlyList<string> WorktreeIds);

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

/// <summary>Repository snapshot.</summary>
/// <param name="Id">Repository identifier.</param>
/// <param name="Name">Repository name.</param>
/// <param name="Path">Main worktree path, or the git directory for a bare repository.</param>
/// <param name="BaseBranch">Effective base branch.</param>
/// <param name="Worktrees">All worktrees.</param>
/// <param name="Overlaps">Overlapping changes.</param>
/// <param name="Topology">Fork tree.</param>
/// <param name="Error">Repository-level error.</param>
public sealed record RepositorySnapshot(
    string Id, string Name, string Path, string? BaseBranch,
    IReadOnlyList<WorktreeSnapshot> Worktrees, IReadOnlyList<Overlap> Overlaps, Topology Topology, UiText? Error);
