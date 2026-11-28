using System.Text.Json;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Storage;
using GitWorktreeMonitor.Git;
using Microsoft.Extensions.Logging;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>仓库监控共享的依赖。</summary>
internal sealed record MonitorContext(
    MonitorOptions Options, RepositoryReader Reader, TimelineStore Timeline, AlertEngine Alerts,
    EventBroadcaster Events, Func<MonitorSettings> Settings, TimeProvider Time, ILogger Logger);

/// <summary>单个仓库的监听与刷新；刷新串行执行。</summary>
internal sealed class RepositoryMonitor : IAsyncDisposable
{
    private readonly MonitorContext _context;
    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private readonly Debouncer _debouncer;

    // 以下三项由 _pendingGate 保护
    private readonly Lock _pendingGate = new();
    private readonly HashSet<string> _pending = [];
    private bool _pendingAll;

    // 以下字段只在持有 _refreshing 时读写
    private readonly Dictionary<string, ChangeWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _activity = [];
    private RepositorySnapshot? _baseline;
    private string? _commonDir;
    private RepositoryLocation? _location;
    private string? _topologyKey;
    private Topology _topology = new([], []);
    private string _published = "";
    private bool _disposed;

    private volatile RepositorySnapshot _snapshot;
    private volatile IReadOnlyList<(string Id, string Path)> _routes = [];

    public RepositoryMonitor(RepositoryConfig config, MonitorContext context)
    {
        Config = config;
        _context = context;
        _debouncer = new Debouncer(context.Options.Quiet, context.Options.MaxDelay, RefreshPendingAsync, context.Time);
        _snapshot = Empty(null);
    }

    public RepositoryConfig Config { get; private set; }

    public RepositorySnapshot Snapshot => _snapshot;

    /// <summary>更换基准分支并重新建立基线。</summary>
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

    /// <summary>重新读取仓库。</summary>
    /// <param name="only">只重读这些 worktree；null 表示全部。</param>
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
                // 保留上次的内容，只标记错误，避免把读取失败当成 worktree 被删
                _location = null;
                Publish(_snapshot with { Error = e.Message });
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
        await _refreshing.WaitAsync();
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
        // 仓库位置只定位一次，读取失败后重新定位
        var location = _location ??= await reader.LocateAsync(Config.Path, ct)
            ?? throw new GitException($"仓库不可用：{Config.Path}");
        _commonDir = location.CommonDir;

        var root = location.Anchor;
        var entries = await reader.ListWorktreesAsync(root, ct);
        var paths = entries.Select(e => e.Path).ToList();
        var baseBranch = await reader.ResolveBaseBranchAsync(root, Config.BaseBranch, ct);
        var baseCommit = baseBranch is null ? null : await reader.ResolveCommitAsync(root, baseBranch, ct);
        var cached = only is null || _baseline is null || _baseline.BaseBranch != baseBranch
            ? []
            : _baseline.Worktrees.ToDictionary(w => w.Id);

        var worktrees = await Task.WhenAll(entries.Select((entry, index) =>
        {
            var id = PathIds.For(entry.Path);
            return !(only?.Contains(id) ?? true) && cached.TryGetValue(id, out var previous)
                ? Task.FromResult(previous)
                : reader.ReadWorktreeAsync(entry, index == 0 && !location.IsBare, baseBranch, paths, ct, baseCommit);
        }));

        await UpdateTopologyAsync(root, baseCommit, worktrees, ct);

        return new RepositorySnapshot(
            Config.Id, DisplayName(root), root, baseBranch,
            worktrees, ConflictDetector.Find(worktrees), _topology, null);
    }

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
                return w with { LastActivity = last, IsActive = now - last < _context.Options.ActiveWindow };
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
            _context.Logger.LogWarning(e, "写入时间线失败：{Repository}", Config.Path);
        }

        foreach (var alert in alerts)
            _context.Events.Publish(new AlertRaised(alert));
    }

    private void Publish(RepositorySnapshot next)
    {
        _snapshot = next;
        // record 中的列表不做结构比较，用序列化结果判断是否有变化
        var serialized = JsonSerializer.Serialize(next, new JsonSerializerOptions { MaxDepth = 512 });
        if (serialized == _published)
            return;

        _published = serialized;
        _context.Events.Publish(new RepositoryUpdated(next));
    }

    private void SyncWatchers(IReadOnlyList<WorktreeSnapshot> worktrees)
    {
        _routes = worktrees.Select(w => (w.Id, w.Path)).ToList();
        var wanted = worktrees.Where(w => !w.IsMissing).Select(w => w.Path).ToList();
        // 主 worktree 内的 .git 已被递归监听覆盖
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
                _watchers[path] = new ChangeWatcher(path, OnChanged, () => OnWatcherError(path));
            }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
            {
                // 监听不了时仍有轮询兜底
                _context.Logger.LogWarning(e, "无法监听目录：{Path}", path);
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
        // 丢掉失效的监听器，下一次刷新时按需重建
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
            _context.Logger.LogError(e, "刷新仓库失败：{Repository}", Config.Path);
        }
    }

    private RepositorySnapshot Empty(string? error) =>
        new(Config.Id, DisplayName(Config.Path), Config.Path, null, [], [], new Topology([], []), error);

    // 裸仓库目录常叫 proj.git，或是项目目录下的 .git / .bare
    private static string DisplayName(string path)
    {
        var name = Path.GetFileName(path);
        if (name is ".git" or ".bare")
            return Path.GetFileName(Path.GetDirectoryName(path)) ?? name;
        return name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }
}
