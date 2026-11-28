namespace GitWorktreeMonitor.Contracts;

/// <summary>时间线条目类型。</summary>
public enum ActivityKind
{
    /// <summary>文件出现改动。</summary>
    FileChanged,

    /// <summary>文件再次修改。</summary>
    FileModified,

    /// <summary>改动已撤销。</summary>
    FileReverted,

    /// <summary>新提交。</summary>
    Committed,

    /// <summary>HEAD 回退或移动。</summary>
    HeadMoved,

    /// <summary>切换分支。</summary>
    BranchSwitched,

    /// <summary>新增 worktree。</summary>
    WorktreeAdded,

    /// <summary>移除 worktree。</summary>
    WorktreeRemoved,
}

/// <summary>时间线条目。</summary>
/// <param name="Id">条目标识；合并更新时保持不变。</param>
/// <param name="Time">发生时间。</param>
/// <param name="RepositoryId">仓库标识。</param>
/// <param name="WorktreeId">worktree 标识。</param>
/// <param name="WorktreeName">worktree 显示名。</param>
/// <param name="Kind">类型。</param>
/// <param name="Path">相关文件。</param>
/// <param name="Detail">说明文字。</param>
public sealed record ActivityEntry(
    string Id, DateTimeOffset Time, string RepositoryId, string WorktreeId, string WorktreeName,
    ActivityKind Kind, string? Path, string Detail);

/// <summary>提醒类型。</summary>
public enum AlertKind
{
    /// <summary>新提交。</summary>
    NewCommit,

    /// <summary>新的重叠文件。</summary>
    NewOverlap,

    /// <summary>活跃后静默。</summary>
    Idle,
}

/// <summary>需要通知用户的事件。</summary>
/// <param name="Key">去重键。</param>
/// <param name="Kind">类型。</param>
/// <param name="RepositoryId">仓库标识。</param>
/// <param name="WorktreeId">worktree 标识。</param>
/// <param name="Title">标题。</param>
/// <param name="Body">正文。</param>
/// <param name="Time">产生时间。</param>
public sealed record Alert(
    string Key, AlertKind Kind, string RepositoryId, string? WorktreeId, string Title, string Body, DateTimeOffset Time);
