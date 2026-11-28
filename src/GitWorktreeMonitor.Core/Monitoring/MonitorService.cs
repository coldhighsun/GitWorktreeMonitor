using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Storage;
using GitWorktreeMonitor.Git;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Implements <see cref="IMonitorService"/>: manages repository monitors and polls as a fallback.</summary>
public sealed class MonitorService : BackgroundService, IMonitorService
{
    private readonly MonitorContext _context;
    private readonly ConfigStore _configStore;
    private readonly SemaphoreSlim _managing = new(1, 1);
    private readonly Lock _listGate = new();
    private readonly List<RepositoryMonitor> _monitors = [];
    private volatile MonitorSettings _settings = new();

    /// <summary>Creates the monitor service.</summary>
    public MonitorService(MonitorOptions options, RepositoryReader reader, TimeProvider time, ILogger<MonitorService> logger)
    {
        _configStore = new ConfigStore(options.DataDirectory);
        _context = new MonitorContext(
            options, reader, new TimelineStore(options.DataDirectory), new AlertEngine(),
            new EventBroadcaster(GetRepositories), () => _settings, time, logger);
    }

    /// <inheritdoc />
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        var config = _configStore.Load();
        _settings = config.Settings;
        lock (_listGate)
            _monitors.AddRange(config.Repositories.Select(r => new RepositoryMonitor(r, _context)));

        await RefreshAllAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        _context.Events.Complete();
        foreach (var monitor in Monitors())
            await monitor.DisposeAsync();
    }

    /// <inheritdoc />
    public IReadOnlyList<RepositorySnapshot> GetRepositories() => Monitors().Select(m => m.Snapshot).ToList();

    /// <inheritdoc />
    public async Task<RepositorySnapshot> AddRepositoryAsync(string path, CancellationToken ct = default)
    {
        // "Copy as path" in Explorer adds quotes
        var trimmed = path.Trim().Trim('"');
        if (!Directory.Exists(trimmed))
            throw new MonitorException(UiText.Of(TextCodes.RepoDirectoryMissing, ("path", trimmed)));

        RepositoryLocation? location;
        try
        {
            location = await _context.Reader.LocateAsync(trimmed, ct);
        }
        catch (GitException e)
        {
            throw new MonitorException(new UiText(TextCodes.RepoReadFailed, Cause: e.Text));
        }

        if (location is null)
            throw new MonitorException(UiText.Of(TextCodes.RepoNotMonitorable, ("path", trimmed)));

        await _managing.WaitAsync(ct);
        try
        {
            var id = PathIds.For(location.CommonDir);
            if (Find(id) is { } existing)
                return existing.Snapshot;

            var monitor = new RepositoryMonitor(new RepositoryConfig(id, location.Anchor, null), _context);
            await monitor.RefreshAsync(null, ct);
            lock (_listGate)
                _monitors.Add(monitor);
            Save();
            _context.Events.Publish(new RepositoryUpdated(monitor.Snapshot));
            return monitor.Snapshot;
        }
        finally
        {
            _managing.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> RemoveRepositoryAsync(string repositoryId, CancellationToken ct = default)
    {
        await _managing.WaitAsync(ct);
        try
        {
            if (Find(repositoryId) is not { } monitor)
                return false;

            lock (_listGate)
                _monitors.Remove(monitor);
            await monitor.DisposeAsync();
            _context.Timeline.Delete(repositoryId);
            Save();
            _context.Events.Publish(new RepositoryRemoved(repositoryId));
            return true;
        }
        finally
        {
            _managing.Release();
        }
    }

    /// <inheritdoc />
    public async Task<RepositorySnapshot?> SetBaseBranchAsync(string repositoryId, string? baseBranch, CancellationToken ct = default)
    {
        await _managing.WaitAsync(ct);
        try
        {
            if (Find(repositoryId) is not { } monitor)
                return null;

            var name = string.IsNullOrWhiteSpace(baseBranch) ? null : baseBranch.Trim();
            if (name is not null && await _context.Reader.ResolveCommitAsync(monitor.Snapshot.Path, name, ct) is null)
                throw new MonitorException(UiText.Of(TextCodes.RepoBranchNotFound, ("name", name)));

            await monitor.SetBaseBranchAsync(name, ct);
            Save();
            return monitor.Snapshot;
        }
        catch (GitException e)
        {
            throw new MonitorException(new UiText(TextCodes.RepoReadFailed, Cause: e.Text));
        }
        finally
        {
            _managing.Release();
        }
    }

    /// <inheritdoc />
    public MonitorSettings GetSettings() => _settings;

    /// <inheritdoc />
    public async Task UpdateSettingsAsync(MonitorSettings settings, CancellationToken ct = default)
    {
        if (settings.IdleMinutes is < 1 or > 240)
            throw new MonitorException(UiText.Of(TextCodes.SettingsIdleRange, ("min", 1), ("max", 240)));

        await _managing.WaitAsync(ct);
        try
        {
            _settings = settings;
            Save();
        }
        finally
        {
            _managing.Release();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ActivityEntry> GetTimeline(string repositoryId, int limit = 200) =>
        Find(repositoryId) is null ? [] : _context.Timeline.Read(repositoryId, limit);

    /// <inheritdoc />
    public async Task<FileDiff?> GetDiffAsync(string worktreeId, string path, DiffScope scope, CancellationToken ct = default)
    {
        foreach (var repository in GetRepositories())
        {
            if (repository.Worktrees.FirstOrDefault(w => w.Id == worktreeId) is not { } worktree)
                continue;

            // Only files in the current change list may be read
            var files = scope == DiffScope.Base ? worktree.SinceBase : worktree.Uncommitted;
            if (files.FirstOrDefault(f => f.Path == path) is not { } change)
                return null;

            try
            {
                return await _context.Reader.ReadDiffAsync(worktree.Path, change, scope, repository.BaseBranch, ct);
            }
            catch (Exception e) when (e is GitException or IOException or UnauthorizedAccessException)
            {
                throw new MonitorException(new UiText(TextCodes.DiffReadFailed, Cause: GitException.TextOf(e)));
            }
        }

        return null;
    }

    /// <inheritdoc />
    public IAsyncEnumerable<MonitorEvent> SubscribeAsync(CancellationToken ct) => _context.Events.SubscribeAsync(ct);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_context.Options.PollInterval, _context.Time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await RefreshAllAsync(stoppingToken);
    }

    private Task RefreshAllAsync(CancellationToken ct) =>
        Task.WhenAll(Monitors().Select(async monitor =>
        {
            try
            {
                await monitor.RefreshAsync(null, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One failing repository must not stop the polling loop
                _context.Logger.LogError(e, "Failed to refresh repository: {Repository}", monitor.Config.Path);
            }
        }));

    private List<RepositoryMonitor> Monitors()
    {
        lock (_listGate)
            return [.. _monitors];
    }

    private RepositoryMonitor? Find(string repositoryId) => Monitors().FirstOrDefault(m => m.Config.Id == repositoryId);

    private void Save() => _configStore.Save(new MonitorConfig(Monitors().Select(m => m.Config).ToList(), _settings));
}
