namespace GitWorktreeMonitor.Contracts;

/// <summary>Diff scope: uncommitted, or relative to the base branch.</summary>
public enum DiffScope
{
    /// <summary>Relative to HEAD.</summary>
    Uncommitted,

    /// <summary>Relative to the fork point from the base branch.</summary>
    Base,
}

/// <summary>Kind of diff line.</summary>
public enum DiffLineKind
{
    /// <summary>Context line.</summary>
    Context,

    /// <summary>Added line.</summary>
    Added,

    /// <summary>Removed line.</summary>
    Removed,
}

/// <summary>A line in a diff.</summary>
/// <param name="Kind">Line kind.</param>
/// <param name="OldNumber">Line number in the old file.</param>
/// <param name="NewNumber">Line number in the new file.</param>
/// <param name="Text">Content without the prefix character.</param>
public sealed record DiffLine(DiffLineKind Kind, int? OldNumber, int? NewNumber, string Text);

/// <summary>A diff hunk.</summary>
/// <param name="Header">The @@ line.</param>
/// <param name="Lines">Lines of the hunk.</param>
public sealed record DiffHunk(string Header, IReadOnlyList<DiffLine> Lines);

/// <summary>Diff of a single file.</summary>
/// <param name="Path">Relative path.</param>
/// <param name="IsBinary">Whether the file is binary.</param>
/// <param name="IsTruncated">Whether the diff was cut off for being too large.</param>
/// <param name="Hunks">Diff hunks.</param>
public sealed record FileDiff(string Path, bool IsBinary, bool IsTruncated, IReadOnlyList<DiffHunk> Hunks);
