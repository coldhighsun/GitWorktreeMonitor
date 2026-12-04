namespace GitWorktreeMonitor.Contracts;

/// <summary>The single entry point through which front ends use monitoring.</summary>
public interface IMonitorService
{
    /// <summary>Current snapshots of all repositories.</summary>
    IReadOnlyList<RepositorySnapshot> GetRepositories();

    /// <summary>Adds a repository; returns the existing snapshot if already added.</summary>
    /// <exception cref="MonitorException">The path is invalid.</exception>
    Task<RepositorySnapshot> AddRepositoryAsync(string path, CancellationToken ct = default);

    /// <summary>Removes a repository and its timeline.</summary>
    Task<bool> RemoveRepositoryAsync(string repositoryId, CancellationToken ct = default);

    /// <summary>Sets the base branch; null means auto-detect.</summary>
    Task<RepositorySnapshot?> SetBaseBranchAsync(string repositoryId, string? baseBranch, CancellationToken ct = default);

    /// <summary>Sets the base branch of one worktree; null makes it follow the repository again.</summary>
    /// <returns>The snapshot of the repository holding the worktree, or null when no repository has it.</returns>
    /// <exception cref="MonitorException">The branch does not exist.</exception>
    Task<RepositorySnapshot?> SetWorktreeBaseAsync(string worktreeId, string? baseBranch, CancellationToken ct = default);

    /// <summary>Reads the settings.</summary>
    MonitorSettings GetSettings();

    /// <summary>Saves the settings.</summary>
    Task UpdateSettingsAsync(MonitorSettings settings, CancellationToken ct = default);

    /// <summary>Reads the timeline, newest first.</summary>
    IReadOnlyList<ActivityEntry> GetTimeline(string repositoryId, int limit = 200);

    /// <summary>Reads the diff of a changed file; returns null if the file is not in the change list.</summary>
    Task<FileDiff?> GetDiffAsync(string worktreeId, string path, DiffScope scope, CancellationToken ct = default);

    /// <summary>Subscribes to the event stream; the first event is always <see cref="Synchronized"/>.</summary>
    IAsyncEnumerable<MonitorEvent> SubscribeAsync(CancellationToken ct);
}
