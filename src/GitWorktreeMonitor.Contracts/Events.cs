namespace GitWorktreeMonitor.Contracts;

/// <summary>Base type of monitor events.</summary>
public abstract record MonitorEvent;

/// <summary>Full state; sent when a subscription starts or after a backlog is dropped.</summary>
/// <param name="Repositories">All repositories.</param>
public sealed record Synchronized(IReadOnlyList<RepositorySnapshot> Repositories) : MonitorEvent;

/// <summary>A repository changed.</summary>
/// <param name="Repository">New snapshot.</param>
public sealed record RepositoryUpdated(RepositorySnapshot Repository) : MonitorEvent;

/// <summary>A repository was removed.</summary>
/// <param name="RepositoryId">Repository identifier.</param>
public sealed record RepositoryRemoved(string RepositoryId) : MonitorEvent;

/// <summary>A timeline entry was added or updated.</summary>
/// <param name="Entry">The entry.</param>
public sealed record ActivityRecorded(ActivityEntry Entry) : MonitorEvent;

/// <summary>An alert was raised.</summary>
/// <param name="Alert">The alert.</param>
public sealed record AlertRaised(Alert Alert) : MonitorEvent;

/// <summary>An error that can be shown to the user as is.</summary>
/// <param name="text">Error description.</param>
public sealed class MonitorException(UiText text) : Exception(text.ToString())
{
    /// <summary>Error description for the client to translate.</summary>
    public UiText Text { get; } = text;
}
