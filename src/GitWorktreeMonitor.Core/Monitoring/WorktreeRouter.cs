namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Decides which worktree a file event belongs to.</summary>
public static class WorktreeRouter
{
    private static readonly StringComparison Comparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Returns the deepest worktree containing the path, or null.</summary>
    public static string? Resolve(string changedPath, IReadOnlyList<(string Id, string Path)> worktrees) =>
        worktrees
            .Where(w => IsUnder(changedPath, w.Path))
            .OrderByDescending(w => w.Path.Length)
            .Select(w => w.Id)
            .FirstOrDefault();

    /// <summary>Whether <paramref name="path"/> is the directory itself or lies below it.</summary>
    public static bool IsUnder(string path, string directory) =>
        path.StartsWith(directory, Comparison)
        && (path.Length == directory.Length || path[directory.Length] == Path.DirectorySeparatorChar);
}
