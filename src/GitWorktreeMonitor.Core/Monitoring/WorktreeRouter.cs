namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>判断文件事件属于哪个 worktree。</summary>
public static class WorktreeRouter
{
    private static readonly StringComparison Comparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>返回包含该路径的最深层 worktree；没有时返回 null。</summary>
    public static string? Resolve(string changedPath, IReadOnlyList<(string Id, string Path)> worktrees) =>
        worktrees
            .Where(w => IsUnder(changedPath, w.Path))
            .OrderByDescending(w => w.Path.Length)
            .Select(w => w.Id)
            .FirstOrDefault();

    /// <summary><paramref name="path"/> 是否为目录本身或位于其下。</summary>
    public static bool IsUnder(string path, string directory) =>
        path.StartsWith(directory, Comparison)
        && (path.Length == directory.Length || path[directory.Length] == Path.DirectorySeparatorChar);
}
