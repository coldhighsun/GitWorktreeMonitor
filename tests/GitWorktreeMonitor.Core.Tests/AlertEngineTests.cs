using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;
using static GitWorktreeMonitor.Core.Tests.Snapshots;

namespace GitWorktreeMonitor.Core.Tests;

public class AlertEngineTests
{
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(5);
    private readonly AlertEngine _engine = new();
    private RepositorySnapshot? _previous;

    private IReadOnlyList<Alert> Step(RepositorySnapshot current, int minute)
    {
        var now = T0.AddMinutes(minute);
        var alerts = _engine.Evaluate(_previous, current, SnapshotDiffer.Diff(_previous, current, now), Idle, now);
        _previous = current;
        return alerts;
    }

    [Fact]
    public void Alert_NewCommit()
    {
        Step(Repo(Worktree("main")), 0);

        var alert = Assert.Single(Step(Repo(Worktree("main", head: "bbbbbbbbbb", headMinutes: 1)), 1));

        Assert.Equal(AlertKind.NewCommit, alert.Kind);
        Assert.Equal("commit:main:bbbbbbbbbb", alert.Key);
        Assert.Equal("repo", alert.RepositoryName);
        Assert.Equal("alert.commit", alert.Body.Code);
        Assert.StartsWith("bbbbbbb", alert.Body.Args!["commit"]);
    }

    [Fact]
    public void Alert_NewOverlapOnlyOnce()
    {
        Step(Repo(Worktree("a"), Worktree("b")), 0);
        var both = Repo(Worktree("a", files: [File("x")]), Worktree("b", files: [File("x")]));

        var overlap = Assert.Single(Step(both, 1), a => a.Kind == AlertKind.NewOverlap);

        Assert.Equal("overlap:repo:x:a,b", overlap.Key);
        Assert.Equal("alert.overlap", overlap.Body.Code);
        Assert.Equal("x", overlap.Body.Args!["path"]);
        Assert.Equal(2, overlap.Body.Items!.Count);
        Assert.DoesNotContain(Step(both, 2), a => a.Kind == AlertKind.NewOverlap);
    }

    private static RepositorySnapshot WithLevel(OverlapLevel level)
    {
        var repo = Repo(Worktree("a", files: [File("x")]), Worktree("b", files: [File("x")]));
        return repo with { Overlaps = repo.Overlaps.Select(o => o with { Level = level }).ToList() };
    }

    [Fact]
    public void Alert_SameFileOverlapIsSilent()
    {
        Step(Repo(Worktree("a"), Worktree("b")), 0);

        Assert.DoesNotContain(Step(WithLevel(OverlapLevel.SameFile), 1), a => a.Kind == AlertKind.NewOverlap);
    }

    [Fact]
    public void Alert_SameRegionOverlapUsesItsOwnText()
    {
        Step(Repo(Worktree("a"), Worktree("b")), 0);

        var alert = Assert.Single(Step(WithLevel(OverlapLevel.SameRegion), 1), a => a.Kind == AlertKind.NewOverlap);

        Assert.Equal("alert.regionOverlap", alert.Body.Code);
        Assert.Equal("x", alert.Body.Args!["path"]);
        Assert.Equal(2, alert.Body.Items!.Count);
    }

    [Fact]
    public void Alert_OverlapReachingTheSameLinesAlertsOnceAndNotWhenItRetreats()
    {
        Step(Repo(Worktree("a"), Worktree("b")), 0);
        Assert.DoesNotContain(Step(WithLevel(OverlapLevel.SameFile), 1), a => a.Kind == AlertKind.NewOverlap);

        Assert.Single(Step(WithLevel(OverlapLevel.SameRegion), 2), a => a.Kind == AlertKind.NewOverlap);
        Assert.DoesNotContain(Step(WithLevel(OverlapLevel.SameRegion), 3), a => a.Kind == AlertKind.NewOverlap);
        Assert.DoesNotContain(Step(WithLevel(OverlapLevel.SameFile), 4), a => a.Kind == AlertKind.NewOverlap);
    }

    [Fact]
    public void Alert_UnknownLevelStillAlertsLikeBefore()
    {
        Step(Repo(Worktree("a"), Worktree("b")), 0);

        var alert = Assert.Single(Step(WithLevel(OverlapLevel.Unknown), 1), a => a.Kind == AlertKind.NewOverlap);

        Assert.Equal("alert.overlap", alert.Body.Code);
    }

    [Fact]
    public void Alert_ManyNewOverlapsBecomeOne()
    {
        var files = Enumerable.Range(0, 6).Select(i => File($"f{i}")).ToArray();
        Step(Repo(Worktree("a"), Worktree("b")), 0);

        var alert = Assert.Single(
            Step(Repo(Worktree("a", files: files), Worktree("b", files: files)), 1), a => a.Kind == AlertKind.NewOverlap);

        Assert.Equal("alert.overlaps", alert.Body.Code);
        Assert.Equal("6", alert.Body.Args!["count"]);
        Assert.Equal("f0", alert.Body.Args["path"]);
    }

    [Fact]
    public void Alert_ExistingOverlapAtStartupIsSilent() =>
        Assert.Empty(Step(Repo(Worktree("a", files: [File("x")]), Worktree("b", files: [File("x")])), 0));

    [Fact]
    public void Alert_IdleOncePerBurst()
    {
        var quiet = Repo(Worktree("main", files: [File("a", "1")]));
        Step(Repo(Worktree("main")), 0);
        Step(quiet, 1);

        Assert.Empty(Step(quiet, 5));
        var idle = Assert.Single(Step(quiet, 6));
        Assert.Equal(AlertKind.Idle, idle.Kind);
        Assert.Equal("main", idle.WorktreeId);
        Assert.Equal("5", idle.Body.Args!["minutes"]);
        Assert.Equal($"idle:main:{T0.AddMinutes(1).Ticks}", idle.Key);
        Assert.Empty(Step(quiet, 7));

        var again = Repo(Worktree("main", files: [File("a", "2")]));
        Step(again, 10);
        Assert.Equal(AlertKind.Idle, Assert.Single(Step(again, 15)).Kind);
    }

    [Fact]
    public void Alert_NoIdleAtStartup()
    {
        var repo = Repo(Worktree("main", files: [File("a")]));
        Step(repo, 0);

        Assert.Empty(Step(repo, 60));
    }

    [Fact]
    public void Alert_RemovedWorktreeDoesNotFireIdle()
    {
        Step(Repo(Worktree("main"), Worktree("wt")), 0);
        Step(Repo(Worktree("main"), Worktree("wt", files: [File("a")])), 1);
        Step(Repo(Worktree("main")), 2);

        Assert.Empty(Step(Repo(Worktree("main")), 30));
    }
}
