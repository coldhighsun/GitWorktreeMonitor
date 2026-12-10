using System.Threading.Channels;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;
using GitWorktreeMonitor.Git;
using GitWorktreeMonitor.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace GitWorktreeMonitor.Core.Tests;

public sealed class MonitorServiceTests : IAsyncLifetime
{
    private readonly string _data = Path.Combine(Path.GetTempPath(), "gwm-tests", Guid.NewGuid().ToString("N"));
    private readonly List<MonitorService> _services = [];
    private TestRepo _repo = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _repo = await TestRepo.CreateAsync();

    public async ValueTask DisposeAsync()
    {
        foreach (var service in _services)
        {
            await service.StopAsync(CancellationToken.None);
            service.Dispose();
        }

        _repo.Dispose();
        if (Directory.Exists(_data))
            Directory.Delete(_data, true);
    }

    private async Task<MonitorService> StartAsync(TimeSpan? poll = null, GitRunner? git = null, TimeSpan? activeWindow = null)
    {
        var options = new MonitorOptions
        {
            DataDirectory = _data,
            PollInterval = poll ?? TimeSpan.FromSeconds(1),
            Quiet = TimeSpan.FromMilliseconds(100),
            ActiveWindow = activeWindow ?? TimeSpan.FromMinutes(2),
        };
        var service = new MonitorService(
            options, new RepositoryReader(git ?? new GitRunner()), TimeProvider.System, NullLogger<MonitorService>.Instance);
        _services.Add(service);
        await service.StartAsync(Ct);
        await service.InitialRefreshCompleted.WaitAsync(Ct);
        return service;
    }

    private static async Task<ChannelReader<MonitorEvent>> CollectAsync(MonitorService service)
    {
        var channel = Channel.CreateUnbounded<MonitorEvent>();
        var token = Ct;
        _ = Task.Run(async () =>
        {
            await foreach (var item in service.SubscribeAsync(token))
                channel.Writer.TryWrite(item);
        }, token);
        Assert.IsType<Synchronized>(await channel.Reader.ReadAsync(token));
        return channel.Reader;
    }

    private static async Task<T> WaitForAsync<T>(ChannelReader<MonitorEvent> events, Func<T, bool> match, int seconds = 5)
        where T : MonitorEvent
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        while (true)
        {
            if (await events.ReadAsync(timeout.Token) is T found && match(found))
                return found;
        }
    }

    private sealed class NeverRunsContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }

    [Fact]
    public async Task StopAsync_StartedUnderASynchronizationContextThatNeverRuns_Completes()
    {
        var service = await StartAsync();
        var previous = SynchronizationContext.Current;
        Task stop;
        SynchronizationContext.SetSynchronizationContext(new NeverRunsContext());
        try
        {
            stop = service.StopAsync(CancellationToken.None);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        var finished = await Task.WhenAny(stop, Task.Delay(TimeSpan.FromSeconds(10), Ct));

        Assert.Same(stop, finished);
    }

    [Fact]
    public async Task Add_InvalidPath_Throws()
    {
        var service = await StartAsync();
        var plain = Directory.CreateDirectory(Path.Combine(_repo.Container, "plain")).FullName;
        var bare = Directory.CreateDirectory(Path.Combine(_repo.Container, "bare.git")).FullName;
        await _repo.GitAsync(bare, "init", "--bare");

        foreach (var (path, code) in new[]
        {
            (Path.Combine(_repo.Container, "nope"), "repo.directoryMissing"),
            (plain, "repo.notMonitorable"),
            (bare, "repo.notMonitorable"),
            ("  ", "repo.directoryMissing"),
        })
        {
            var error = await Assert.ThrowsAsync<MonitorException>(() => service.AddRepositoryAsync(path, Ct));
            Assert.Equal(code, error.Text.Code);
        }

        Assert.Empty(service.GetRepositories());
        Assert.False(File.Exists(Path.Combine(_data, "config.json")));
    }

    [Fact]
    public async Task Add_ViaTwoWorktreePaths_Deduplicates()
    {
        var linked = await _repo.AddWorktreeAsync("wt", "feat/a");
        var service = await StartAsync();

        var first = await service.AddRepositoryAsync($"\"{_repo.Root}\"", Ct);
        var second = await service.AddRepositoryAsync(linked, Ct);

        Assert.Equal(first.Id, second.Id);
        var repository = Assert.Single(service.GetRepositories());
        Assert.Equal("repo", repository.Name);
        Assert.Equal("main", repository.BaseBranch);
        Assert.Equal(2, repository.Worktrees.Count);
        Assert.NotEmpty(repository.Ruler.Stops);
        Assert.Empty(service.GetTimeline(repository.Id));
    }

    [Fact]
    public async Task Add_BareRepositoryWorktree_SurvivesRemovingTheFirstWorktree()
    {
        var bare = Path.Combine(_repo.Container, "proj.git");
        await _repo.GitAsync(_repo.Container, "clone", "--bare", _repo.Root, bare);
        var first = Path.Combine(_repo.Container, "a-first");
        var second = Path.Combine(_repo.Container, "b-second");
        await _repo.GitAsync(bare, "worktree", "add", "-b", "feat/a", first);
        await _repo.GitAsync(bare, "worktree", "add", "-b", "feat/b", second);
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(first, Ct);

        Assert.Equal("proj", added.Name);
        Assert.Equal("main", added.BaseBranch);
        Assert.Equal(2, added.Worktrees.Count);
        Assert.All(added.Worktrees, w => Assert.False(w.IsMain));
        Assert.NotNull(await service.SetBaseBranchAsync(added.Id, "main", Ct));

        await _repo.GitAsync(bare, "worktree", "remove", first);
        await service.StopAsync(Ct);
        var restarted = Assert.Single((await StartAsync()).GetRepositories());
        Assert.Null(restarted.Error);
        Assert.Equal("feat/b", Assert.Single(restarted.Worktrees).Branch);
    }

    [Fact]
    public async Task Poll_NothingChanged_ReusesRulerAndOverlapsAndPublishesNothing()
    {
        await _repo.AddWorktreeAsync("wt", "feat/a");
        var git = new GitRunner();
        var service = await StartAsync(TimeSpan.FromMilliseconds(200), git);
        var first = await service.AddRepositoryAsync(_repo.Root, Ct);
        var events = await CollectAsync(service);

        // One polling round runs at least four git commands (worktree list, base branch, one status per worktree),
        // so this many new invocations prove that several rounds ran without any change in the repository
        var target = git.Invocations + 12;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (git.Invocations < target)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }

        var current = Assert.Single(service.GetRepositories());
        Assert.Same(first.Ruler, current.Ruler);
        Assert.Same(first.Overlaps, current.Overlaps);
        Assert.False(events.TryRead(out var unexpected), $"Unexpected event: {unexpected}");
    }

    [Fact]
    public async Task Add_BaseBranchWithUpstream_ReportsBaseRemoteAndTracksChanges()
    {
        var bare = Path.Combine(_repo.Container, "origin.git");
        await _repo.GitAsync(_repo.Container, "clone", "--bare", _repo.Root, bare);
        await _repo.GitAsync(_repo.Root, "remote", "add", "origin", bare);
        await _repo.GitAsync(_repo.Root, "fetch", "origin");
        await _repo.GitAsync(_repo.Root, "branch", "--set-upstream-to=origin/main", "main");
        var service = await StartAsync(TimeSpan.FromMinutes(10));

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);
        // Newer git sets origin/HEAD on fetch, which makes origin/main the base; choose the local branch explicitly
        var withBase = await service.SetBaseBranchAsync(added.Id, "main", Ct);

        Assert.NotNull(withBase);
        Assert.Equal(new RemoteSync("origin/main", 0, 0), withBase.BaseRemote);
        Assert.Equal(new RemoteSync("origin/main", 0, 0), withBase.Worktrees[0].Remote);

        var events = await CollectAsync(service);
        _repo.Write("local.txt", "x\n");
        await _repo.CommitAllAsync("local");

        var update = await WaitForAsync<RepositoryUpdated>(events, u => u.Repository.BaseRemote?.Ahead == 1);
        Assert.Equal(new RemoteSync("origin/main", 1, 0), update.Repository.Worktrees[0].Remote);
    }

    [Fact]
    public async Task Add_MergedBranchAndRemovedDirectory_AreSuggestedForCleanup()
    {
        var merged = await _repo.AddWorktreeAsync("merged", "feat/merged");
        await _repo.AddWorktreeAsync("fresh", "feat/fresh");
        var gone = await _repo.AddWorktreeAsync("gone", "feat/gone");
        _repo.Write("feature.txt", "x\n", merged);
        await _repo.CommitAllAsync("feature", merged);
        await _repo.GitAsync(_repo.Root, "merge", "feat/merged");
        Directory.Delete(gone, true);
        // Nothing counts as recent activity, so only the other conditions decide
        var service = await StartAsync(activeWindow: TimeSpan.Zero);

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        CleanupHint? HintOf(string branch) => added.Worktrees.Single(w => w.Branch == branch).Cleanup;
        Assert.Null(added.Worktrees[0].Cleanup);
        Assert.Equal(CleanupHint.Merged, HintOf("feat/merged"));
        Assert.Null(HintOf("feat/fresh"));
        Assert.Equal(CleanupHint.Missing, HintOf("feat/gone"));
    }

    [Fact]
    public async Task Add_RecentlyActiveMergedBranch_IsNotSuggested()
    {
        var merged = await _repo.AddWorktreeAsync("merged", "feat/merged");
        _repo.Write("feature.txt", "x\n", merged);
        await _repo.CommitAllAsync("feature", merged);
        await _repo.GitAsync(_repo.Root, "merge", "feat/merged");
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        Assert.All(added.Worktrees, w => Assert.Null(w.Cleanup));
    }

    // A 30 line file on main, with two worktrees forked from it
    private async Task<(string A, string B)> AddBigFileWorktreesAsync()
    {
        _repo.Write("big.txt", BigFile());
        await _repo.CommitAllAsync("big");
        return (await _repo.AddWorktreeAsync("a", "feat/a"), await _repo.AddWorktreeAsync("b", "feat/b"));
    }

    private static string BigFile(params int[] changedLines) =>
        string.Concat(Enumerable.Range(1, 30).Select(i => changedLines.Contains(i) ? $"changed {i}\n" : $"line {i}\n"));

    private static OverlapLevel? LevelOf(RepositorySnapshot repository) =>
        repository.Overlaps.SingleOrDefault(o => o.Path == "big.txt")?.Level;

    [Fact]
    public async Task Add_SameFileDifferentLines_IsSameFile()
    {
        var (a, b) = await AddBigFileWorktreesAsync();
        _repo.Write("big.txt", BigFile(2), a);
        _repo.Write("big.txt", BigFile(20), b);
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        Assert.Equal(OverlapLevel.SameFile, LevelOf(added));
    }

    [Fact]
    public async Task Add_SameFileSameOrAdjacentLines_IsSameRegion()
    {
        var (a, b) = await AddBigFileWorktreesAsync();
        _repo.Write("big.txt", BigFile(5), a);
        _repo.Write("big.txt", BigFile(6), b);
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        Assert.Equal(OverlapLevel.SameRegion, LevelOf(added));
    }

    [Fact]
    public async Task Add_ThreeWorktreesOnlyTwoCollide_EachGetsItsOwnLevel()
    {
        var (a, b) = await AddBigFileWorktreesAsync();
        var c = await _repo.AddWorktreeAsync("c", "feat/c");
        _repo.Write("big.txt", BigFile(5), a);
        _repo.Write("big.txt", BigFile(5, 5), b);
        _repo.Write("big.txt", BigFile(25), c);
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        var overlap = added.Overlaps.Single(o => o.Path == "big.txt");
        var levels = overlap.Levels!;
        string IdOf(string branch) => added.Worktrees.Single(w => w.Branch == branch).Id;
        Assert.Equal(OverlapLevel.SameRegion, overlap.Level);
        Assert.Equal(OverlapLevel.SameRegion, levels[IdOf("feat/a")]);
        Assert.Equal(OverlapLevel.SameRegion, levels[IdOf("feat/b")]);
        Assert.Equal(OverlapLevel.SameFile, levels[IdOf("feat/c")]);
        // Only the two that collide name each other; the third is not mentioned as a partner
        Assert.Equal([IdOf("feat/b")], overlap.Touching![IdOf("feat/a")]);
        Assert.Equal([IdOf("feat/a")], overlap.Touching[IdOf("feat/b")]);
        Assert.False(overlap.Touching.ContainsKey(IdOf("feat/c")));
    }

    [Fact]
    public async Task Add_CommittedAndUncommittedChanges_AreComparedTogether()
    {
        var (a, b) = await AddBigFileWorktreesAsync();
        _repo.Write("big.txt", BigFile(10), a);
        await _repo.CommitAllAsync("a edits line 10", a);
        _repo.Write("big.txt", BigFile(10, 11), b);
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        Assert.Equal(OverlapLevel.SameRegion, LevelOf(added));
    }

    [Fact]
    public async Task Add_NewFileCreatedInTwoWorktrees_IsSameRegion()
    {
        var a = await _repo.AddWorktreeAsync("a", "feat/a");
        var b = await _repo.AddWorktreeAsync("b", "feat/b");
        _repo.Write("new.txt", "one\n", a);
        _repo.Write("new.txt", "two\ntwo\n", b);
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        Assert.Equal(OverlapLevel.SameRegion, added.Overlaps.Single(o => o.Path == "new.txt").Level);
    }

    [Fact]
    public async Task Add_WorktreesForkedFromDifferentCommits_AreUnknown()
    {
        var (a, _) = await AddBigFileWorktreesAsync();
        // main moves on, then c forks from the newer commit: a and c have different fork points, so their line numbers do not compare
        _repo.Write("other.txt", "x\n");
        await _repo.CommitAllAsync("main moves on");
        var c = await _repo.AddWorktreeAsync("c", "feat/c");
        _repo.Write("big.txt", BigFile(2), a);
        _repo.Write("big.txt", BigFile(20), c);
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        Assert.Equal(OverlapLevel.Unknown, LevelOf(added));
    }

    [Fact]
    public async Task Overlap_LevelFollowsTheEdits()
    {
        var (a, b) = await AddBigFileWorktreesAsync();
        _repo.Write("big.txt", BigFile(2), a);
        _repo.Write("big.txt", BigFile(20), b);
        // Polling is set very long to make sure the file watcher triggers this
        var service = await StartAsync(TimeSpan.FromMinutes(10));
        var added = await service.AddRepositoryAsync(_repo.Root, Ct);
        Assert.Equal(OverlapLevel.SameFile, LevelOf(added));
        var events = await CollectAsync(service);

        _repo.Write("big.txt", BigFile(20), a);

        var update = await WaitForAsync<RepositoryUpdated>(events, u => LevelOf(u.Repository) == OverlapLevel.SameRegion);
        Assert.Equal(OverlapLevel.SameRegion, LevelOf(update.Repository));
    }

    [Fact]
    public async Task Add_BaseBranchWithoutUpstream_HasNoBaseRemote()
    {
        var service = await StartAsync();

        var added = await service.AddRepositoryAsync(_repo.Root, Ct);

        Assert.Null(added.BaseRemote);
        Assert.Null(added.Worktrees[0].Remote);
    }

    [Fact]
    public async Task Poll_AfterCommit_RebuildsRuler()
    {
        await _repo.AddWorktreeAsync("wt", "feat/a");
        var service = await StartAsync(TimeSpan.FromMilliseconds(200));
        var first = await service.AddRepositoryAsync(_repo.Root, Ct);
        var events = await CollectAsync(service);

        await _repo.CommitAllAsync("second");

        await WaitForAsync<RepositoryUpdated>(events, u => u.Repository.Worktrees[0].Head?.Subject == "second");
        var current = Assert.Single(service.GetRepositories());
        Assert.NotSame(first.Ruler, current.Ruler);
    }

    [Fact]
    public async Task Subscribe_StartsWithSynchronized()
    {
        var service = await StartAsync();
        await service.AddRepositoryAsync(_repo.Root, Ct);

        await using var enumerator = service.SubscribeAsync(Ct).GetAsyncEnumerator(Ct);
        Assert.True(await enumerator.MoveNextAsync());

        Assert.Single(Assert.IsType<Synchronized>(enumerator.Current).Repositories);
    }

    [Fact]
    public async Task FileWrite_PublishesUpdateAndActivity()
    {
        // Polling is set very long to make sure the file watcher triggers this
        var service = await StartAsync(TimeSpan.FromMinutes(10));
        var repository = await service.AddRepositoryAsync(_repo.Root, Ct);
        var events = await CollectAsync(service);

        _repo.Write("new.txt", "x\n");

        var update = await WaitForAsync<RepositoryUpdated>(events, u => u.Repository.Worktrees[0].Uncommitted.Count == 1);
        Assert.True(update.Repository.Worktrees[0].IsActive);
        var activity = await WaitForAsync<ActivityRecorded>(events, _ => true);
        Assert.Equal("new.txt", activity.Entry.Path);
        Assert.Equal(activity.Entry, Assert.Single(service.GetTimeline(repository.Id)));
    }

    [Fact]
    public async Task Commit_PublishesAlert()
    {
        var service = await StartAsync(TimeSpan.FromMinutes(10));
        await service.AddRepositoryAsync(_repo.Root, Ct);
        var events = await CollectAsync(service);

        await _repo.CommitAllAsync("second");

        var alert = await WaitForAsync<AlertRaised>(events, a => a.Alert.Kind == AlertKind.NewCommit);
        Assert.Contains("second", alert.Alert.Body.Args!["commit"]);
    }

    [Fact]
    public async Task NewWorktree_IsDiscovered_AndCanBeRemovedAndReadded()
    {
        var service = await StartAsync();
        await service.AddRepositoryAsync(_repo.Root, Ct);
        var events = await CollectAsync(service);

        var path = await _repo.AddWorktreeAsync("wt", "feat/a");
        await WaitForAsync<RepositoryUpdated>(events, u => u.Repository.Worktrees.Count == 2, 10);

        // Monitoring must not get in the way of removing and re-adding at the same path
        await _repo.GitAsync(_repo.Root, "worktree", "remove", path);
        await WaitForAsync<RepositoryUpdated>(events, u => u.Repository.Worktrees.Count == 1, 10);
        await _repo.GitAsync(_repo.Root, "worktree", "add", path, "feat/a");
        var update = await WaitForAsync<RepositoryUpdated>(events, u => u.Repository.Worktrees.Count == 2, 10);
        Assert.Null(update.Repository.Worktrees[1].Error);
    }

    [Fact]
    public async Task GetDiff_PathNotInChanges_ReturnsNull()
    {
        _repo.Write("new.txt", "x\n");
        var service = await StartAsync();
        var worktree = (await service.AddRepositoryAsync(_repo.Root, Ct)).Worktrees[0];

        Assert.NotNull(await service.GetDiffAsync(worktree.Id, "new.txt", DiffScope.Uncommitted, Ct));
        foreach (var path in new[] { "readme.txt", "../repo/new.txt", Path.Combine(_repo.Root, "new.txt"), ".git/config" })
            Assert.Null(await service.GetDiffAsync(worktree.Id, path, DiffScope.Uncommitted, Ct));
        Assert.Null(await service.GetDiffAsync("unknown", "new.txt", DiffScope.Uncommitted, Ct));
    }

    [Fact]
    public async Task SetBaseBranch_ResetsBaseline()
    {
        await _repo.GitAsync(_repo.Root, "branch", "dev");
        var service = await StartAsync();
        var repository = await service.AddRepositoryAsync(_repo.Root, Ct);

        var updated = await service.SetBaseBranchAsync(repository.Id, "dev", Ct);

        Assert.Equal("dev", updated!.BaseBranch);
        Assert.Empty(service.GetTimeline(repository.Id));
        await Assert.ThrowsAsync<MonitorException>(() => service.SetBaseBranchAsync(repository.Id, "nope", Ct));
        Assert.Null(await service.SetBaseBranchAsync("unknown", null, Ct));
    }

    // A dev branch two commits ahead of main, a worktree on it, and a worktree "feat/a" forked from main
    private async Task<(string DevPath, string FeaturePath)> AddDevAndFeatureAsync()
    {
        var feature = await _repo.AddWorktreeAsync("a", "feat/a");
        var dev = await _repo.AddWorktreeAsync("d", "dev");
        _repo.Write("dev1.txt", "1\n", dev);
        await _repo.CommitAllAsync("dev 1", dev);
        _repo.Write("dev2.txt", "2\n", dev);
        await _repo.CommitAllAsync("dev 2", dev);
        return (dev, feature);
    }

    private static WorktreeSnapshot WorktreeOn(RepositorySnapshot repository, string branch) =>
        repository.Worktrees.Single(w => w.Branch == branch);

    [Fact]
    public async Task SetWorktreeBase_OtherBranch_ComparesOnlyThatWorktreeAgainstIt()
    {
        await AddDevAndFeatureAsync();
        var service = await StartAsync();
        var repository = await service.AddRepositoryAsync(_repo.Root, Ct);
        var feature = WorktreeOn(repository, "feat/a");
        Assert.Equal(0, feature.Behind);

        var updated = await service.SetWorktreeBaseAsync(feature.Id, "dev", Ct);

        var changed = WorktreeOn(updated!, "feat/a");
        Assert.Equal("dev", changed.BaseBranch);
        Assert.Equal("dev", changed.BaseOverride);
        Assert.Equal(2, changed.Behind);
        // The others and the repository keep following the base branch of the repository
        Assert.Equal("main", updated!.BaseBranch);
        var main = WorktreeOn(updated, "main");
        Assert.Equal("main", main.BaseBranch);
        Assert.Null(main.BaseOverride);
    }

    [Fact]
    public async Task SetWorktreeBase_Cleared_FollowsTheRepositoryAgain()
    {
        await AddDevAndFeatureAsync();
        var service = await StartAsync();
        var repository = await service.AddRepositoryAsync(_repo.Root, Ct);
        var feature = WorktreeOn(repository, "feat/a");
        await service.SetWorktreeBaseAsync(feature.Id, "dev", Ct);

        var updated = await service.SetWorktreeBaseAsync(feature.Id, null, Ct);

        var changed = WorktreeOn(updated!, "feat/a");
        Assert.Equal("main", changed.BaseBranch);
        Assert.Null(changed.BaseOverride);
        Assert.Equal(0, changed.Behind);
    }

    [Fact]
    public async Task SetWorktreeBase_UnknownBranchOrWorktree_IsRejected()
    {
        var service = await StartAsync();
        var repository = await service.AddRepositoryAsync(_repo.Root, Ct);

        await Assert.ThrowsAsync<MonitorException>(() => service.SetWorktreeBaseAsync(repository.Worktrees[0].Id, "nope", Ct));
        Assert.Null(await service.SetWorktreeBaseAsync("unknown", "main", Ct));
    }

    [Fact]
    public async Task SetWorktreeBase_IsStoredAndFallsBackWhenTheBranchIsGone()
    {
        await AddDevAndFeatureAsync();
        await _repo.GitAsync(_repo.Root, "branch", "tmp");
        var service = await StartAsync();
        var repository = await service.AddRepositoryAsync(_repo.Root, Ct);
        var feature = WorktreeOn(repository, "feat/a");
        await service.SetWorktreeBaseAsync(feature.Id, "tmp", Ct);
        await service.StopAsync(CancellationToken.None);

        var restarted = await StartAsync();
        Assert.Equal("tmp", WorktreeOn(restarted.GetRepositories().Single(), "feat/a").BaseOverride);
        await restarted.StopAsync(CancellationToken.None);
        await _repo.GitAsync(_repo.Root, "branch", "-D", "tmp");

        var again = await StartAsync();

        // The choice is kept, so it works again if the branch comes back, but the comparison uses the repository's base meanwhile
        var fallback = WorktreeOn(again.GetRepositories().Single(), "feat/a");
        Assert.Equal("tmp", fallback.BaseOverride);
        Assert.Equal("main", fallback.BaseBranch);
    }

    [Fact]
    public async Task SetWorktreeBase_DifferentForkPoints_MakeAnOverlapUnknown()
    {
        var (dev, feature) = await AddDevAndFeatureAsync();
        // "side" sits on a commit of the feature branch, so measured from it the feature forked later than from main
        _repo.Write("f1.txt", "1\n", feature);
        await _repo.CommitAllAsync("feature 1", feature);
        await _repo.GitAsync(_repo.Root, "branch", "side", "feat/a");
        _repo.Write("shared.txt", "a\nb\nc\n", feature);
        _repo.Write("shared.txt", "x\ny\nz\n", dev);
        var service = await StartAsync();
        var repository = await service.AddRepositoryAsync(_repo.Root, Ct);
        Assert.Equal(OverlapLevel.SameRegion, repository.Overlaps.Single(o => o.Path == "shared.txt").Level);

        var updated = await service.SetWorktreeBaseAsync(WorktreeOn(repository, "feat/a").Id, "side", Ct);

        // Different fork points: the lines cannot be compared any more, so a conflict cannot be ruled out
        Assert.Equal(OverlapLevel.Unknown, updated!.Overlaps.Single(o => o.Path == "shared.txt").Level);
    }

    [Fact]
    public async Task Settings_ValidatedAndPersisted()
    {
        var service = await StartAsync();

        await Assert.ThrowsAsync<MonitorException>(() => service.UpdateSettingsAsync(new MonitorSettings(0), Ct));
        await Assert.ThrowsAsync<MonitorException>(() => service.UpdateSettingsAsync(new MonitorSettings(241), Ct));
        await service.UpdateSettingsAsync(new MonitorSettings(12), Ct);

        Assert.Equal(12, (await StartAsync()).GetSettings().IdleMinutes);
    }

    [Theory]
    [InlineData(1, null, "settings.pollRange")]
    [InlineData(301, null, "settings.pollRange")]
    [InlineData(null, 0, "settings.activeRange")]
    [InlineData(null, 241, "settings.activeRange")]
    public async Task Settings_PollAndActiveOutOfRange_Throw(int? poll, int? active, string code)
    {
        var service = await StartAsync();

        var error = await Assert.ThrowsAsync<MonitorException>(
            () => service.UpdateSettingsAsync(new MonitorSettings(5, poll, active), Ct));

        Assert.Equal(code, error.Text.Code);
        Assert.Equal(new MonitorSettings(), service.GetSettings());
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("*.log")]
    [InlineData("what?")]
    [InlineData("..")]
    [InlineData(".")]
    public async Task Settings_IgnoredDirectoryThatIsNotAName_Throws(string name)
    {
        var service = await StartAsync();

        var error = await Assert.ThrowsAsync<MonitorException>(
            () => service.UpdateSettingsAsync(new MonitorSettings(5, null, null, ["dist", name]), Ct));

        Assert.Equal("settings.ignoredInvalid", error.Text.Code);
        Assert.Equal(name, error.Text.Args!["name"]);
    }

    [Fact]
    public async Task Settings_TooManyIgnoredDirectories_Throws()
    {
        var service = await StartAsync();
        var names = Enumerable.Range(0, 51).Select(i => $"dir{i}").ToList();

        var error = await Assert.ThrowsAsync<MonitorException>(
            () => service.UpdateSettingsAsync(new MonitorSettings(5, null, null, names), Ct));

        Assert.Equal("settings.ignoredTooMany", error.Text.Code);
    }

    [Fact]
    public async Task Settings_IgnoredDirectories_AreCleanedAndPersisted()
    {
        var service = await StartAsync();

        await service.UpdateSettingsAsync(new MonitorSettings(5, 30, 10, [" dist ", "", "Dist", ".venv", "  "]), Ct);

        var saved = service.GetSettings();
        Assert.Equal(["dist", ".venv"], saved.IgnoredDirectories);
        var restarted = (await StartAsync()).GetSettings();
        Assert.Equal(30, restarted.PollSeconds);
        Assert.Equal(10, restarted.ActiveMinutes);
        Assert.Equal(["dist", ".venv"], restarted.IgnoredDirectories);
    }

    [Fact]
    public async Task Settings_PollIntervalChange_AppliesWithoutWaitingForTheOldInterval()
    {
        var git = new GitRunner();
        // The option says ten minutes, so without the setting nothing would be read again during this test
        var service = await StartAsync(TimeSpan.FromMinutes(10), git);
        await service.AddRepositoryAsync(_repo.Root, Ct);
        var before = git.Invocations;

        await service.UpdateSettingsAsync(new MonitorSettings(5, 2), Ct);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (git.Invocations == before)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        }
    }

    [Fact]
    public async Task Settings_ActiveMinutes_OverridesTheOption()
    {
        // The option makes nothing active; the setting then makes a fresh commit count as recent activity
        var service = await StartAsync(TimeSpan.FromMilliseconds(200), activeWindow: TimeSpan.Zero);
        var added = await service.AddRepositoryAsync(_repo.Root, Ct);
        Assert.False(added.Worktrees[0].IsActive);
        var events = await CollectAsync(service);

        await service.UpdateSettingsAsync(new MonitorSettings(5, null, 60), Ct);

        var update = await WaitForAsync<RepositoryUpdated>(events, u => u.Repository.Worktrees[0].IsActive);
        Assert.True(update.Repository.Worktrees[0].IsActive);
    }

    [Fact]
    public async Task Settings_IgnoredDirectories_ApplyToRunningWatchers()
    {
        // Polling is set very long, so only the file watcher can notice a change
        var service = await StartAsync(TimeSpan.FromMinutes(10));
        await service.AddRepositoryAsync(_repo.Root, Ct);
        var events = await CollectAsync(service);

        _repo.Write("generated/a.txt", "x\n");
        await WaitForAsync<RepositoryUpdated>(events, u => u.Repository.Worktrees[0].Uncommitted.Count == 1);
        // The activity entry follows the update; take it out of the way so that only later events are counted
        await WaitForAsync<ActivityRecorded>(events, _ => true);

        // One write can reach the watcher as several events (directory created, file created, file changed), and the
        // debouncer may split them into more than one refresh; let those trailing refreshes finish and drop their events
        await Task.Delay(TimeSpan.FromSeconds(2), Ct);
        while (events.TryRead(out _))
        {
        }

        await service.UpdateSettingsAsync(new MonitorSettings(5, null, null, ["generated"]), Ct);
        _repo.Write("generated/b.txt", "y\n");
        await Task.Delay(TimeSpan.FromSeconds(2), Ct);

        Assert.False(events.TryRead(out var unexpected), $"Unexpected event: {unexpected}");
    }

    [Fact]
    public async Task Restart_RestoresRepositories_AndRemoveDeletes()
    {
        var first = await StartAsync();
        var repository = await first.AddRepositoryAsync(_repo.Root, Ct);
        await first.StopAsync(Ct);

        var second = await StartAsync();
        Assert.Equal(repository.Id, Assert.Single(second.GetRepositories()).Id);

        Assert.True(await second.RemoveRepositoryAsync(repository.Id, Ct));
        Assert.False(await second.RemoveRepositoryAsync(repository.Id, Ct));
        Assert.Empty((await StartAsync()).GetRepositories());
    }

    [Fact]
    public async Task Restart_WithDeletedRepository_ShowsError()
    {
        var first = await StartAsync();
        var other = await TestRepo.CreateAsync();
        await first.AddRepositoryAsync(other.Root, Ct);
        await first.StopAsync(Ct);
        other.Dispose();

        var second = await StartAsync();

        Assert.NotNull(Assert.Single(second.GetRepositories()).Error);
    }
}
