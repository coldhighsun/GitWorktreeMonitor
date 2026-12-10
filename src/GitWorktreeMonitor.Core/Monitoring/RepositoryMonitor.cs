using System.Text.Json;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Storage;
using GitWorktreeMonitor.Git;
using Microsoft.Extensions.Logging;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Dependencies shared by repository monitors.</summary>
internal sealed record MonitorContext(
    MonitorOptions Options, RepositoryReader Reader, TimelineStore Timeline, AlertEngine Alerts,
    EventBroadcaster Events, Func<MonitorSettings> Settings, TimeProvider Time, ILogger Logger)
{
    /// <summary>How long after a change a worktree counts as active: the setting, or the option when none is set.</summary>
    public TimeSpan ActiveWindow =>
        Settings().ActiveMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : Options.ActiveWindow;

    /// <summary>Time between full refreshes: the setting, or the option when none is set.</summary>
    public TimeSpan PollInterval =>
        Settings().PollSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : Options.PollInterval;
}

/// <summary>Watches and refreshes one repository; refreshes run one at a time.</summary>
internal sealed class RepositoryMonitor : IAsyncDisposable
{
    private readonly MonitorContext _context;
    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private readonly Debouncer _debouncer;

    /// <summary>
    /// Tells overlaps on the same lines from overlaps elsewhere in the same file; only used while holding the refresh lock.
    /// </summary>
    private readonly OverlapAnalyzer _overlapAnalyzer;

    // The next three are guarded by _pendingGate
    private readonly Lock _pendingGate = new();
    private readonly HashSet<string> _pending = [];
    private bool _pendingAll;

    // The fields below are only accessed while holding _refreshing
    private readonly Dictionary<string, ChangeWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _activity = [];
    private RepositorySnapshot? _baseline;
    private string? _commonDir;
    private RepositoryLocation? _location;
    private string? _topologyKey;
    private Topology _topology = new([], []);
    /// <summary>
    /// The topology the current ruler was built from; while it is unchanged the ruler can be reused.
    /// </summary>
    private Topology? _rulerTopology;
    private string _published = "";
    private bool _disposed;

    private volatile RepositorySnapshot _snapshot;
    private volatile IReadOnlyList<(string Id, string Path)> _routes = [];

    public RepositoryMonitor(RepositoryConfig config, MonitorContext context)
    {
        Config = config;
        _context = context;
        _overlapAnalyzer = new OverlapAnalyzer(context.Reader);
        _debouncer = new Debouncer(context.Options.Quiet, context.Options.MaxDelay, RefreshPendingAsync, context.Time);
        _snapshot = Empty(null);
    }

    public RepositoryConfig Config { get; private set; }

    public RepositorySnapshot Snapshot => _snapshot;

    /// <summary>Changes the base branch and starts a new baseline.</summary>
    public async Task SetBaseBranchAsync(string? baseBranch, CancellationToken ct)
    {
        await _refreshing.WaitAsync(ct);
        try
        {
            Config = Config with { BaseBranch = baseBranch };
            _baseline = null;
        }
        finally
        {
            _refreshing.Release();
        }

        await RefreshAsync(null, ct);
    }

    /// <summary>
    /// Sets the base branch of one worktree, or lets it follow the repository again, and starts a new baseline.
    /// Choices for worktrees that no longer exist are dropped on the way, so the stored list does not grow without bound.
    /// </summary>
    /// <param name="worktreeId">The worktree.</param>
    /// <param name="baseBranch">The branch; null removes the choice.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task SetWorktreeBaseAsync(string worktreeId, string? baseBranch, CancellationToken ct)
    {
        await _refreshing.WaitAsync(ct);
        try
        {
            // Only a snapshot that was read successfully tells which worktrees are gone; after a failed read
            // everything would look gone and every other choice would be lost
            var reliable = _snapshot.Error is null && _snapshot.Worktrees.Count > 0;
            var known = _snapshot.Worktrees.Select(w => w.Id).ToHashSet();
            var bases = (Config.WorktreeBases ?? new Dictionary<string, string>())
                .Where(pair => (!reliable || known.Contains(pair.Key)) && pair.Key != worktreeId)
                .ToDictionary();
            if (baseBranch is not null)
            {
                bases[worktreeId] = baseBranch;
            }

            Config = Config with { WorktreeBases = bases.Count == 0 ? null : bases };
            _baseline = null;
        }
        finally
        {
            _refreshing.Release();
        }

        await RefreshAsync(null, ct);
    }

    /// <summary>Reads the repository again.</summary>
    /// <param name="only">Re-read only these worktrees; null means all.</param>
    public async Task RefreshAsync(IReadOnlySet<string>? only, CancellationToken ct)
    {
        await _refreshing.WaitAsync(ct);
        try
        {
            if (_disposed)
                return;

            RepositorySnapshot next;
            try
            {
                next = await ReadAsync(only, ct);
            }
            catch (Exception e) when (e is GitException or IOException or UnauthorizedAccessException)
            {
                // Keep the previous content and only flag the error, so a failed read is not taken for removed worktrees
                _location = null;
                Publish(_snapshot with { Error = GitException.TextOf(e) });
                SyncWatchers(_snapshot.Worktrees);
                return;
            }

            Apply(next);
        }
        finally
        {
            _refreshing.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _debouncer.Dispose();
        await _refreshing.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            foreach (var watcher in _watchers.Values)
                watcher.Dispose();
            _watchers.Clear();
        }
        finally
        {
            _refreshing.Release();
        }
    }

    private async Task<RepositorySnapshot> ReadAsync(IReadOnlySet<string>? only, CancellationToken ct)
    {
        var reader = _context.Reader;
        // Locate the repository once; locate it again after a failed read
        var location = _location ??= await reader.LocateAsync(Config.Path, ct)
            ?? throw new GitException(UiText.Of(TextCodes.RepoUnavailable, ("path", Config.Path)));
        _commonDir = location.CommonDir;

        var root = location.Anchor;
        var entries = await reader.ListWorktreesAsync(root, ct);
        var paths = entries.Select(e => e.Path).ToList();
        var resolved = await reader.ResolveBaseAsync(root, Config.BaseBranch, ct);
        var baseBranch = resolved?.Branch;
        var baseCommit = resolved?.Commit;
        var baseRemote = baseBranch is null ? null : await reader.ReadRemoteSyncAsync(root, baseBranch, ct);
        var cached = only is null || _baseline is null || _baseline.BaseBranch != baseBranch
            ? []
            : _baseline.Worktrees.ToDictionary(w => w.Id);

        // A worktree may have a base branch of its own; one that no longer resolves falls back to the repository's
        var overrides = Config.WorktreeBases ?? new Dictionary<string, string>();
        var ownBases = new Dictionary<string, (string Branch, string Commit)?>();
        foreach (var name in overrides.Values.Distinct())
        {
            ownBases[name] = await reader.ResolveCommitAsync(root, name, ct) is { } commit ? (name, commit) : null;
        }

        var bases = new Dictionary<string, (string? Branch, string? Commit)>();
        foreach (var entry in entries)
        {
            var id = PathIds.For(entry.Path);
            bases[id] = overrides.TryGetValue(id, out var chosen) && ownBases[chosen] is { } found
                ? found
                : (baseBranch, baseCommit);
        }

        var worktrees = await Task.WhenAll(entries.Select((entry, index) =>
        {
            var id = PathIds.For(entry.Path);
            var own = bases[id];
            var chosen = overrides.GetValueOrDefault(id);
            return !(only?.Contains(id) ?? true) && cached.TryGetValue(id, out var previous)
                && previous.BaseBranch == own.Branch && previous.BaseOverride == chosen
                    ? Task.FromResult(previous)
                    : ReadOwnAsync(entry, index == 0 && !location.IsBare, own, chosen, paths, ct);
        }));

        await UpdateTopologyAsync(root, baseCommit, worktrees, ct);

        // Overlaps and the ruler depend only on these inputs; reuse the previous results when none changed,
        // which also lets Publish skip serialization by reference comparison
        if (_baseline is { Error: null } previous
            && ReferenceEquals(_rulerTopology, _topology)
            && previous.BaseBranch == baseBranch
            && previous.BaseRemote == baseRemote
            && previous.Worktrees.Count == worktrees.Length
            && previous.Worktrees.Zip(worktrees).All(pair => SameContent(pair.First, pair.Second)))
        {
            return previous with { Name = DisplayName(root), Path = root, Worktrees = worktrees };
        }

        _rulerTopology = _topology;
        var overlaps = await _overlapAnalyzer.AnalyzeAsync(
            ConflictDetector.Find(worktrees), worktrees, baseBranch, baseCommit, ct, bases);
        return new RepositorySnapshot(
            Config.Id, DisplayName(root), root, baseBranch,
            worktrees, overlaps, RulerBuilder.Build(_topology, worktrees, baseBranch), null, baseRemote);
    }

    /// <summary>Reads one worktree against its own base branch and notes which base that was.</summary>
    private async Task<WorktreeSnapshot> ReadOwnAsync(
        WorktreeEntry entry, bool isMain, (string? Branch, string? Commit) own, string? chosen,
        IReadOnlyList<string> paths, CancellationToken ct)
    {
        var snapshot = await _context.Reader.ReadWorktreeAsync(entry, isMain, own.Branch, paths, ct, own.Commit);
        return snapshot with { BaseBranch = own.Branch, BaseOverride = chosen };
    }

    /// <summary>
    /// Whether two reads of a worktree agree on everything except the activity fields added by <see cref="Apply"/>.
    /// </summary>
    /// <param name="previous">The worktree as stored in the baseline.</param>
    /// <param name="current">The worktree as just read.</param>
    /// <returns>True when only the activity fields can differ.</returns>
    private static bool SameContent(WorktreeSnapshot previous, WorktreeSnapshot current) =>
        current with { LastActivity = previous.LastActivity, IsActive = previous.IsActive, Cleanup = previous.Cleanup } == previous;

    private async Task UpdateTopologyAsync(
        string mainPath, string? baseCommit, IReadOnlyList<WorktreeSnapshot> worktrees, CancellationToken ct)
    {
        var tips = worktrees
            .Where(w => w.HeadSha is not null)
            .Select(w => new TopologyTip(w.HeadSha!, w.Id, false))
            .ToList();
        if (baseCommit is not null)
            tips.Insert(0, new TopologyTip(baseCommit, null, true));

        var key = string.Join('|', tips.Select(t => $"{t.Sha}:{t.WorktreeId}:{t.IsBase}"));
        if (key == _topologyKey)
            return;

        var commits = await _context.Reader.ReadFirstParentGraphAsync(mainPath, tips.Select(t => t.Sha).ToList(), ct: ct);
        _topology = TopologyBuilder.Build(commits, tips);
        _topologyKey = key;
    }

    private void Apply(RepositorySnapshot next)
    {
        var now = _context.Time.GetUtcNow();
        var entries = SnapshotDiffer.Diff(_baseline, next, now);
        foreach (var entry in entries)
            _activity[entry.WorktreeId] = now;

        next = next with
        {
            Worktrees = next.Worktrees.Select(w =>
            {
                var last = _activity.TryGetValue(w.Id, out var seen) && !(w.LastActivity > seen) ? seen : w.LastActivity;
                var active = w with { LastActivity = last, IsActive = now - last < _context.ActiveWindow };
                return active with { Cleanup = CleanupAdvisor.Advise(active, active.BaseBranch ?? next.BaseBranch) };
            }).ToList(),
        };

        var idle = TimeSpan.FromMinutes(_context.Settings().IdleMinutes);
        var alerts = _context.Alerts.Evaluate(_baseline, next, entries, idle, now);
        _baseline = next;
        SyncWatchers(next.Worktrees);
        Publish(next);

        try
        {
            foreach (var stored in _context.Timeline.Append(Config.Id, entries))
                _context.Events.Publish(new ActivityRecorded(stored));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _context.Logger.LogWarning(e, "Failed to write the timeline: {Repository}", Config.Path);
        }

        foreach (var alert in alerts)
            _context.Events.Publish(new AlertRaised(alert));
    }

    private void Publish(RepositorySnapshot next)
    {
        var previous = _snapshot;
        _snapshot = next;
        // Cheap check first: shared immutable parts and equal worktrees mean the serialized form cannot differ
        if (IsUnchanged(previous, next))
        {
            return;
        }

        // Lists inside records are not compared structurally, so compare the serialized form
        var serialized = JsonSerializer.Serialize(next);
        if (serialized == _published)
            return;

        _published = serialized;
        _context.Events.Publish(new RepositoryUpdated(next));
    }

    /// <summary>
    /// Conservative equality: true only when the snapshots are certainly identical, so a false result still needs the serialized comparison.
    /// </summary>
    private bool IsUnchanged(RepositorySnapshot previous, RepositorySnapshot next) =>
        _published.Length > 0
        && ReferenceEquals(previous.Ruler, next.Ruler)
        && ReferenceEquals(previous.Overlaps, next.Overlaps)
        && previous.Id == next.Id
        && previous.Name == next.Name
        && previous.Path == next.Path
        && previous.BaseBranch == next.BaseBranch
        && previous.BaseRemote == next.BaseRemote
        && previous.Error == next.Error
        && previous.Worktrees.SequenceEqual(next.Worktrees);

    private void SyncWatchers(IReadOnlyList<WorktreeSnapshot> worktrees)
    {
        _routes = worktrees.Select(w => (w.Id, w.Path)).ToList();
        var wanted = worktrees.Where(w => !w.IsMissing).Select(w => w.Path).ToList();
        // The .git inside the main worktree is already covered by its recursive watcher
        if (_commonDir is not null && !wanted.Any(p => WorktreeRouter.IsUnder(_commonDir, p)))
            wanted.Add(_commonDir);
        wanted.RemoveAll(p => !Directory.Exists(p));

        foreach (var stale in _watchers.Keys.Except(wanted, StringComparer.OrdinalIgnoreCase).ToList())
        {
            _watchers.Remove(stale, out var watcher);
            watcher!.Dispose();
        }

        foreach (var path in wanted.Where(p => !_watchers.ContainsKey(p)))
        {
            try
            {
                _watchers[path] = new ChangeWatcher(path, OnChanged, () => OnWatcherError(path), () => _context.Settings().IgnoredDirectories);
            }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
            {
                // Polling still covers directories that cannot be watched
                _context.Logger.LogWarning(e, "Cannot watch directory: {Path}", path);
            }
        }
    }

    private void OnChanged(string path)
    {
        var inGit = _commonDir is { } common && WorktreeRouter.IsUnder(path, common);
        Request(inGit ? null : WorktreeRouter.Resolve(path, _routes));
    }

    private void OnWatcherError(string path)
    {
        // Drop the broken watcher; the next refresh recreates it if needed
        _ = Task.Run(async () =>
        {
            await _refreshing.WaitAsync();
            try
            {
                if (_watchers.Remove(path, out var watcher))
                    watcher.Dispose();
            }
            finally
            {
                _refreshing.Release();
            }

            Request(null);
        });
    }

    private void Request(string? worktreeId)
    {
        lock (_pendingGate)
        {
            if (worktreeId is null)
                _pendingAll = true;
            else
                _pending.Add(worktreeId);
        }

        _debouncer.Signal();
    }

    private async Task RefreshPendingAsync()
    {
        HashSet<string>? only;
        lock (_pendingGate)
        {
            only = _pendingAll ? null : [.. _pending];
            _pending.Clear();
            _pendingAll = false;
        }

        try
        {
            await RefreshAsync(only, CancellationToken.None);
        }
        catch (Exception e)
        {
            _context.Logger.LogError(e, "Failed to refresh repository: {Repository}", Config.Path);
        }
    }

    private RepositorySnapshot Empty(UiText? error) =>
        new(Config.Id, DisplayName(Config.Path), Config.Path, null, [], [], new Ruler([], [], [], [], []), error);

    // Bare repository directories are often named proj.git, or are .git / .bare inside the project folder
    private static string DisplayName(string path)
    {
        var name = Path.GetFileName(path);
        if (name is ".git" or ".bare")
            return Path.GetFileName(Path.GetDirectoryName(path)) ?? name;
        return name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }
}
