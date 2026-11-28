namespace GitWorktreeMonitor.Contracts;

/// <summary>Kind of timeline entry.</summary>
public enum ActivityKind
{
    /// <summary>A file got a change.</summary>
    FileChanged,

    /// <summary>A changed file was modified again.</summary>
    FileModified,

    /// <summary>A change was reverted.</summary>
    FileReverted,

    /// <summary>New commit.</summary>
    Committed,

    /// <summary>HEAD was reset or moved.</summary>
    HeadMoved,

    /// <summary>Branch switched.</summary>
    BranchSwitched,

    /// <summary>Worktree added.</summary>
    WorktreeAdded,

    /// <summary>Worktree removed.</summary>
    WorktreeRemoved,
}

/// <summary>A timeline entry.</summary>
/// <param name="Id">Entry identifier; unchanged when entries are merged.</param>
/// <param name="Time">When it happened.</param>
/// <param name="RepositoryId">Repository identifier.</param>
/// <param name="WorktreeId">Worktree identifier.</param>
/// <param name="WorktreeName">Worktree display name.</param>
/// <param name="Kind">Entry kind.</param>
/// <param name="Path">Related file; null for bulk summaries and non-file entries.</param>
/// <param name="Detail">Language-neutral description; empty when <paramref name="Text"/> is set.</param>
/// <param name="Text">Description the client translates.</param>
public sealed record ActivityEntry(
    string Id, DateTimeOffset Time, string RepositoryId, string WorktreeId, string WorktreeName,
    ActivityKind Kind, string? Path, string Detail, UiText? Text = null);

/// <summary>Kind of alert.</summary>
public enum AlertKind
{
    /// <summary>New commit.</summary>
    NewCommit,

    /// <summary>New overlapping file.</summary>
    NewOverlap,

    /// <summary>Quiet after being active.</summary>
    Idle,
}

/// <summary>An event the user should be notified about.</summary>
/// <param name="Key">Deduplication key.</param>
/// <param name="Kind">Alert kind.</param>
/// <param name="RepositoryId">Repository identifier.</param>
/// <param name="WorktreeId">Worktree identifier.</param>
/// <param name="RepositoryName">Repository name, for the title.</param>
/// <param name="Body">Body the client translates.</param>
/// <param name="Time">When it was raised.</param>
public sealed record Alert(
    string Key, AlertKind Kind, string RepositoryId, string? WorktreeId, string RepositoryName, UiText Body, DateTimeOffset Time);
