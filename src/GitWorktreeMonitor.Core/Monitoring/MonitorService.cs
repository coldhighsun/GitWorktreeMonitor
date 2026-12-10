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

    /// <summary>Longest quiet time or active window, in minutes.</summary>
    private const int MaxMinutes = 240;

    /// <summary>Shortest polling interval, in seconds; shorter would only burn CPU on git calls.</summary>
    private const int MinPollSeconds = 2;

    /// <summary>Longest polling interval, in seconds.</summary>
    private const int MaxPollSeconds = 300;

    /// <summary>Most ignored directory names.</summary>
    private const int MaxIgnoredDirectories = 50;

    /// <summary>Longest ignored directory name.</summary>
    private const int MaxDirectoryNameLength = 100;

    /// <summary>
    /// Cancelled and replaced whenever the settings change, which ends the current wait between two refreshes.
    /// </summary>
    private CancellationTokenSource _settingsChanged = new();

    /// <summary>
    /// Completed when the first read of all repositories has finished, whatever its outcome.
    /// </summary>
    private readonly TaskCompletionSource _initialRefresh = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Completes once the repositories configured at startup have been read for the first time; until then they have empty snapshots.
    /// </summary>
    public Task InitialRefreshCompleted => _initialRefresh.Task;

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

        // The first read of the repositories runs in the background (see ExecuteAsync), so the host can listen at once
        await base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // The caller may wait for this on a thread that owns a synchronization context (the window's), so nothing here may resume on it
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        _context.Events.Complete();
        foreach (var monitor in Monitors())
            await monitor.DisposeAsync().ConfigureAwait(false);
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
    public async Task<RepositorySnapshot?> SetWorktreeBaseAsync(string worktreeId, string? baseBranch, CancellationToken ct = default)
    {
        await _managing.WaitAsync(ct);
        try
        {
            var monitor = Monitors().FirstOrDefault(m => m.Snapshot.Worktrees.Any(w => w.Id == worktreeId));
            if (monitor is null)
            {
                return null;
            }

            var name = string.IsNullOrWhiteSpace(baseBranch) ? null : baseBranch.Trim();
            if (name is not null && await _context.Reader.ResolveCommitAsync(monitor.Snapshot.Path, name, ct) is null)
            {
                throw new MonitorException(UiText.Of(TextCodes.RepoBranchNotFound, ("name", name)));
            }

            await monitor.SetWorktreeBaseAsync(worktreeId, name, ct);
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
        var valid = Validate(settings);

        await _managing.WaitAsync(ct);
        try
        {
            _settings = valid;
            Save();
        }
        finally
        {
            _managing.Release();
        }

        // Cut the current wait short, so a new polling interval applies at once instead of after the old one ends
        Interlocked.Exchange(ref _settingsChanged, new CancellationTokenSource()).Cancel();
    }

    /// <summary>
    /// Checks the ranges and cleans the list of ignored directories: names are trimmed and de-duplicated, empty lines dropped.
    /// </summary>
    /// <param name="settings">Settings as sent by the client.</param>
    /// <returns>The settings to store.</returns>
    /// <exception cref="MonitorException">A value is out of range or is not a plain directory name.</exception>
    private static MonitorSettings Validate(MonitorSettings settings)
    {
        if (settings.IdleMinutes is < 1 or > MaxMinutes)
        {
            throw new MonitorException(UiText.Of(TextCodes.SettingsIdleRange, ("min", 1), ("max", MaxMinutes)));
        }

        if (settings.PollSeconds is < MinPollSeconds or > MaxPollSeconds)
        {
            throw new MonitorException(UiText.Of(TextCodes.SettingsPollRange, ("min", MinPollSeconds), ("max", MaxPollSeconds)));
        }

        if (settings.ActiveMinutes is < 1 or > MaxMinutes)
        {
            throw new MonitorException(UiText.Of(TextCodes.SettingsActiveRange, ("min", 1), ("max", MaxMinutes)));
        }

        var names = settings.IgnoredDirectories
            .Select(name => name?.Trim() ?? "")
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (names.Count > MaxIgnoredDirectories)
        {
            throw new MonitorException(UiText.Of(TextCodes.SettingsIgnoredTooMany, ("max", MaxIgnoredDirectories)));
        }

        // Only a single directory name makes sense: a path or a pattern would silently never match
        var bad = names.FirstOrDefault(name =>
            name is "." or ".." || name.Length > MaxDirectoryNameLength || name.IndexOfAny(['/', '\\', '*', '?', '\0']) >= 0);
        if (bad is not null)
        {
            throw new MonitorException(UiText.Of(TextCodes.SettingsIgnoredInvalid, ("name", bad)));
        }

        return settings with { IgnoredDirectories = names };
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
                return await _context.Reader.ReadDiffAsync(worktree.Path, change, scope, worktree.BaseBranch ?? repository.BaseBranch, ct);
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
        try
        {
            await RefreshAllAsync(stoppingToken);
        }
        finally
        {
            _initialRefresh.TrySetResult();
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            // Read the interval each round so a changed setting applies; an update of the settings ends the wait early
            using var wake = CancellationTokenSource.CreateLinkedTokenSource(
                stoppingToken, Volatile.Read(ref _settingsChanged).Token);
            try
            {
                await Task.Delay(_context.PollInterval, _context.Time, wake.Token);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                continue;
            }

            await RefreshAllAsync(stoppingToken);
        }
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
