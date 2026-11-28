namespace GitWorktreeMonitor.Contracts;

/// <summary>全局设置。</summary>
/// <param name="IdleMinutes">活跃后静默多少分钟发提醒。</param>
public sealed record MonitorSettings(int IdleMinutes = 5);

/// <summary>被监控仓库的配置。</summary>
/// <param name="Id">仓库标识。</param>
/// <param name="Path">主 worktree 路径。</param>
/// <param name="BaseBranch">手动指定的基准分支。</param>
public sealed record RepositoryConfig(string Id, string Path, string? BaseBranch);
