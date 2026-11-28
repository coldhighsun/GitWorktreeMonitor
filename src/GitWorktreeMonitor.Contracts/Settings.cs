namespace GitWorktreeMonitor.Contracts;

/// <summary>Global settings.</summary>
/// <param name="IdleMinutes">Quiet minutes after activity before an alert is raised.</param>
public sealed record MonitorSettings(int IdleMinutes = 5);

/// <summary>Configuration of a monitored repository.</summary>
/// <param name="Id">Repository identifier.</param>
/// <param name="Path">Main worktree path, or the git directory for a bare repository.</param>
/// <param name="BaseBranch">Manually chosen base branch.</param>
public sealed record RepositoryConfig(string Id, string Path, string? BaseBranch);
