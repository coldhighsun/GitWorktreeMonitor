namespace GitWorktreeMonitor.Contracts;

/// <summary>监控事件基类。</summary>
public abstract record MonitorEvent;

/// <summary>全量状态；订阅开始或积压丢弃后发送。</summary>
/// <param name="Repositories">全部仓库。</param>
public sealed record Synchronized(IReadOnlyList<RepositorySnapshot> Repositories) : MonitorEvent;

/// <summary>仓库状态更新。</summary>
/// <param name="Repository">新快照。</param>
public sealed record RepositoryUpdated(RepositorySnapshot Repository) : MonitorEvent;

/// <summary>仓库被移除。</summary>
/// <param name="RepositoryId">仓库标识。</param>
public sealed record RepositoryRemoved(string RepositoryId) : MonitorEvent;

/// <summary>时间线新增或更新。</summary>
/// <param name="Entry">条目。</param>
public sealed record ActivityRecorded(ActivityEntry Entry) : MonitorEvent;

/// <summary>产生提醒。</summary>
/// <param name="Alert">提醒。</param>
public sealed record AlertRaised(Alert Alert) : MonitorEvent;

/// <summary>可直接展示给用户的错误。</summary>
/// <param name="message">错误说明。</param>
public sealed class MonitorException(string message) : Exception(message);
