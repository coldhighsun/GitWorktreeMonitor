namespace GitWorktreeMonitor.Contracts;

/// <summary>监控功能对界面层暴露的唯一入口。</summary>
public interface IMonitorService
{
    /// <summary>当前全部仓库快照。</summary>
    IReadOnlyList<RepositorySnapshot> GetRepositories();

    /// <summary>添加仓库；已存在时返回现有快照。</summary>
    /// <exception cref="MonitorException">路径无效。</exception>
    Task<RepositorySnapshot> AddRepositoryAsync(string path, CancellationToken ct = default);

    /// <summary>移除仓库及其时间线。</summary>
    Task<bool> RemoveRepositoryAsync(string repositoryId, CancellationToken ct = default);

    /// <summary>设置基准分支，null 表示自动探测。</summary>
    Task<RepositorySnapshot?> SetBaseBranchAsync(string repositoryId, string? baseBranch, CancellationToken ct = default);

    /// <summary>读取设置。</summary>
    MonitorSettings GetSettings();

    /// <summary>保存设置。</summary>
    Task UpdateSettingsAsync(MonitorSettings settings, CancellationToken ct = default);

    /// <summary>读取时间线，新的在前。</summary>
    IReadOnlyList<ActivityEntry> GetTimeline(string repositoryId, int limit = 200);

    /// <summary>读取改动文件的 diff；文件不在改动列表中时返回 null。</summary>
    Task<FileDiff?> GetDiffAsync(string worktreeId, string path, DiffScope scope, CancellationToken ct = default);

    /// <summary>订阅事件流，第一个事件恒为 <see cref="Synchronized"/>。</summary>
    IAsyncEnumerable<MonitorEvent> SubscribeAsync(CancellationToken ct);
}
