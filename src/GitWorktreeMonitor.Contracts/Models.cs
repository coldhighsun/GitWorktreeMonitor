namespace GitWorktreeMonitor.Contracts;

/// <summary>文件的改动类型。</summary>
public enum ChangeKind
{
    /// <summary>已添加。</summary>
    Added,

    /// <summary>已修改。</summary>
    Modified,

    /// <summary>已删除。</summary>
    Deleted,

    /// <summary>已重命名。</summary>
    Renamed,

    /// <summary>未跟踪。</summary>
    Untracked,

    /// <summary>合并冲突。</summary>
    Conflicted,
}

/// <summary>一个改动文件。</summary>
/// <param name="Path">相对 worktree 根目录的路径（正斜杠）。</param>
/// <param name="OldPath">重命名前的路径。</param>
/// <param name="Kind">改动类型。</param>
/// <param name="Added">新增行数。</param>
/// <param name="Removed">删除行数。</param>
/// <param name="IsBinary">是否二进制文件。</param>
/// <param name="Fingerprint">内容指纹，变化表示文件被再次修改。</param>
public sealed record FileChange(string Path, string? OldPath, ChangeKind Kind, int Added, int Removed, bool IsBinary, string Fingerprint);

/// <summary>提交摘要。</summary>
/// <param name="Sha">完整提交号。</param>
/// <param name="Subject">提交标题。</param>
/// <param name="Time">提交时间。</param>
public sealed record CommitInfo(string Sha, string Subject, DateTimeOffset Time);

/// <summary>某一时刻的 worktree 状态。</summary>
/// <param name="Id">由路径派生的稳定标识。</param>
/// <param name="Path">绝对路径。</param>
/// <param name="Name">目录名。</param>
/// <param name="Branch">分支名；detached 时为 null。</param>
/// <param name="HeadSha">HEAD 提交号；尚无提交时为 null。</param>
/// <param name="IsMain">是否主 worktree。</param>
/// <param name="IsMissing">目录是否缺失。</param>
/// <param name="Ahead">领先基准分支的提交数。</param>
/// <param name="Behind">落后基准分支的提交数。</param>
/// <param name="Head">HEAD 提交。</param>
/// <param name="Uncommitted">相对 HEAD 的改动。</param>
/// <param name="SinceBase">相对基准分支分叉点的改动。</param>
/// <param name="OmittedFiles">因数量过多而省略的文件数。</param>
/// <param name="LastActivity">最后活动时间。</param>
/// <param name="IsActive">近期是否有变化。</param>
/// <param name="Error">读取失败原因。</param>
public sealed record WorktreeSnapshot(
    string Id, string Path, string Name, string? Branch, string? HeadSha, bool IsMain, bool IsMissing,
    int? Ahead, int? Behind, CommitInfo? Head,
    IReadOnlyList<FileChange> Uncommitted, IReadOnlyList<FileChange> SinceBase,
    int OmittedFiles, DateTimeOffset? LastActivity, bool IsActive, string? Error);

/// <summary>被多个 worktree 同时改动的路径。</summary>
/// <param name="Path">相对路径。</param>
/// <param name="WorktreeIds">改动它的 worktree。</param>
public sealed record Overlap(string Path, IReadOnlyList<string> WorktreeIds);

/// <summary>分叉树节点。</summary>
/// <param name="Sha">提交号。</param>
/// <param name="Subject">提交标题。</param>
/// <param name="CommitsFromParent">距父节点的提交数，根节点为 0。</param>
/// <param name="WorktreeIds">HEAD 位于此提交的 worktree。</param>
/// <param name="IsBaseHead">是否基准分支顶端。</param>
/// <param name="IsOnTrunk">是否位于基准分支主干上。</param>
/// <param name="MergedFrom">本段内合并进来的提交。</param>
/// <param name="Children">子节点。</param>
public sealed record TopologyNode(
    string Sha, string Subject, int CommitsFromParent, IReadOnlyList<string> WorktreeIds,
    bool IsBaseHead, bool IsOnTrunk, IReadOnlyList<string> MergedFrom, IReadOnlyList<TopologyNode> Children);

/// <summary>仓库的分叉树。</summary>
/// <param name="Roots">树根。</param>
/// <param name="UnrelatedWorktreeIds">与基准分支无共同历史（或超出回溯范围）的 worktree。</param>
public sealed record Topology(IReadOnlyList<TopologyNode> Roots, IReadOnlyList<string> UnrelatedWorktreeIds);

/// <summary>仓库快照。</summary>
/// <param name="Id">仓库标识。</param>
/// <param name="Name">仓库名。</param>
/// <param name="Path">主 worktree 路径。</param>
/// <param name="BaseBranch">生效的基准分支。</param>
/// <param name="Worktrees">全部 worktree。</param>
/// <param name="Overlaps">重叠改动。</param>
/// <param name="Topology">分叉树。</param>
/// <param name="Error">仓库级错误。</param>
public sealed record RepositorySnapshot(
    string Id, string Name, string Path, string? BaseBranch,
    IReadOnlyList<WorktreeSnapshot> Worktrees, IReadOnlyList<Overlap> Overlaps, Topology Topology, string? Error);
