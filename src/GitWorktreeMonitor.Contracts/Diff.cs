namespace GitWorktreeMonitor.Contracts;

/// <summary>diff 范围：未提交，或相对基准分支。</summary>
public enum DiffScope
{
    /// <summary>相对 HEAD。</summary>
    Uncommitted,

    /// <summary>相对基准分支分叉点。</summary>
    Base,
}

/// <summary>diff 行类型。</summary>
public enum DiffLineKind
{
    /// <summary>上下文行。</summary>
    Context,

    /// <summary>新增行。</summary>
    Added,

    /// <summary>删除行。</summary>
    Removed,
}

/// <summary>diff 中的一行。</summary>
/// <param name="Kind">行类型。</param>
/// <param name="OldNumber">旧文件行号。</param>
/// <param name="NewNumber">新文件行号。</param>
/// <param name="Text">不含前缀符号的内容。</param>
public sealed record DiffLine(DiffLineKind Kind, int? OldNumber, int? NewNumber, string Text);

/// <summary>diff 块。</summary>
/// <param name="Header">@@ 行。</param>
/// <param name="Lines">块内各行。</param>
public sealed record DiffHunk(string Header, IReadOnlyList<DiffLine> Lines);

/// <summary>单个文件的 diff。</summary>
/// <param name="Path">相对路径。</param>
/// <param name="IsBinary">是否二进制。</param>
/// <param name="IsTruncated">是否因过大被截断。</param>
/// <param name="Hunks">各 diff 块。</param>
public sealed record FileDiff(string Path, bool IsBinary, bool IsTruncated, IReadOnlyList<DiffHunk> Hunks);
