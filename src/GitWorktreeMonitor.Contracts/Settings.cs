namespace GitWorktreeMonitor.Contracts;

/// <summary>Global settings.</summary>
/// <param name="IdleMinutes">Quiet minutes after activity before an alert is raised.</param>
/// <param name="PollSeconds">Seconds between full refreshes, which catch what file watching misses; null uses the built-in default.</param>
/// <param name="ActiveMinutes">Minutes after a change during which a worktree counts as active; null uses the built-in default.</param>
/// <param name="IgnoredDirectories">Names of directories whose file events are ignored; null means <see cref="DefaultIgnoredDirectories"/>.</param>
public sealed record MonitorSettings(
    int IdleMinutes = 5, int? PollSeconds = null, int? ActiveMinutes = null, IReadOnlyList<string>? IgnoredDirectories = null)
{
    /// <summary>Directories that hold generated files, so changes inside them are no signal.</summary>
    public static IReadOnlyList<string> DefaultIgnoredDirectories { get; } = ["node_modules", "bin", "obj"];

    /// <summary>Names of directories whose file events are ignored; never null.</summary>
    public IReadOnlyList<string> IgnoredDirectories { get; init; } = IgnoredDirectories ?? DefaultIgnoredDirectories;
}

/// <summary>Configuration of a monitored repository.</summary>
/// <param name="Id">Repository identifier.</param>
/// <param name="Path">Main worktree path, or the git directory for a bare repository.</param>
/// <param name="BaseBranch">Manually chosen base branch.</param>
/// <param name="WorktreeBases">Base branches chosen for single worktrees, by worktree id; null or empty when there are none.</param>
public sealed record RepositoryConfig(
    string Id, string Path, string? BaseBranch, IReadOnlyDictionary<string, string>? WorktreeBases = null);
