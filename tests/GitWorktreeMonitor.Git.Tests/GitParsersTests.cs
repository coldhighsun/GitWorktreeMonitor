using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Git.Tests;

public class GitParsersTests
{
    private static string Z(params string[] parts) => string.Concat(parts.Select(p => p + "\0"));

    [Fact]
    public void WorktreeList_ParsesMainDetachedBarePrunable()
    {
        var output = Z(
            "worktree C:/repo", "HEAD 1111111111111111111111111111111111111111", "branch refs/heads/main", "",
            "worktree C:/repo-login", "HEAD 2222222222222222222222222222222222222222", "branch refs/heads/feat/login", "",
            "worktree C:/repo-detached", "HEAD 3333333333333333333333333333333333333333", "detached", "prunable gitdir file points to non-existent location", "",
            "worktree C:/repo.git", "bare", "");

        var list = GitParsers.ParseWorktreeList(output);

        Assert.Equal(4, list.Count);
        Assert.Equal("feat/login", list[1].Branch);
        Assert.False(list[0].IsDetached);
        Assert.True(list[2].IsDetached);
        Assert.True(list[2].IsPrunable);
        Assert.Null(list[2].Branch);
        Assert.True(list[3].IsBare);
        Assert.Null(list[3].HeadSha);
    }

    [Fact]
    public void WorktreeList_ParsesLockedWithAndWithoutReason()
    {
        var output = Z(
            "worktree C:/repo", "HEAD 1111111111111111111111111111111111111111", "branch refs/heads/main", "",
            "worktree C:/repo-a", "HEAD 2222222222222222222222222222222222222222", "branch refs/heads/a", "locked", "",
            "worktree C:/repo-b", "HEAD 3333333333333333333333333333333333333333", "branch refs/heads/b", "locked on a usb stick", "");

        var list = GitParsers.ParseWorktreeList(output);

        Assert.Equal([false, true, true], list.Select(e => e.IsLocked));
    }

    [Fact]
    public void Status_WithUpstream_ParsesRemoteSync()
    {
        var output = Z("# branch.oid " + new string('a', 40), "# branch.head feat/a", "# branch.upstream origin/feat/a", "# branch.ab +3 -2");

        var status = GitParsers.ParseStatus(output);

        Assert.Equal(new RemoteSync("origin/feat/a", 3, 2), status.Remote);
    }

    [Fact]
    public void Status_WithoutUpstreamOrWithDeletedUpstream_HasNoRemoteSync()
    {
        var head = "# branch.oid " + new string('a', 40);

        Assert.Null(GitParsers.ParseStatus(Z(head, "# branch.head main")).Remote);
        // git leaves out branch.ab when the upstream no longer exists
        Assert.Null(GitParsers.ParseStatus(Z(head, "# branch.head main", "# branch.upstream origin/main")).Remote);
    }

    [Theory]
    [InlineData("origin/main", "", 0, 0)]
    [InlineData("origin/main", "ahead 2", 2, 0)]
    [InlineData("origin/main", "behind 5", 0, 5)]
    [InlineData("origin/main", "ahead 1, behind 3", 1, 3)]
    public void ParseTrack_ReadsAheadAndBehind(string upstream, string track, int ahead, int behind)
    {
        Assert.Equal(new RemoteSync(upstream, ahead, behind), GitParsers.ParseTrack(upstream, track));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("", "ahead 1")]
    [InlineData("origin/main", "gone")]
    public void ParseTrack_NoUsableUpstream_ReturnsNull(string upstream, string track)
    {
        Assert.Null(GitParsers.ParseTrack(upstream, track));
    }

    [Fact]
    public void Status_ParsesAllEntryKinds()
    {
        var h = new string('a', 40);
        var output = Z(
            "# branch.oid " + h,
            "# branch.head main",
            $"1 .M N... 100644 100644 100644 {h} {h} src/app one.cs",
            $"1 A. N... 000000 100644 100644 {h} {h} added.cs",
            $"1 .D N... 100644 100644 000000 {h} {h} gone.cs",
            $"2 R. N... 100644 100644 100644 {h} {h} R100 b name.txt", "a b.txt",
            $"u UU N... 100644 100644 100644 100644 {h} {h} {h} clash.cs",
            "? 中文 文件.txt");

        var status = GitParsers.ParseStatus(output);

        Assert.Equal("main", status.Branch);
        Assert.Equal(h, status.HeadSha);
        Assert.Equal(
            [
                new StatusEntry("src/app one.cs", null, ChangeKind.Modified),
                new StatusEntry("added.cs", null, ChangeKind.Added),
                new StatusEntry("gone.cs", null, ChangeKind.Deleted),
                new StatusEntry("b name.txt", "a b.txt", ChangeKind.Renamed),
                new StatusEntry("clash.cs", null, ChangeKind.Conflicted),
                new StatusEntry("中文 文件.txt", null, ChangeKind.Untracked),
            ],
            status.Entries);
    }

    [Fact]
    public void Status_DetachedAndInitialAreNull()
    {
        var status = GitParsers.ParseStatus(Z("# branch.oid (initial)", "# branch.head (detached)"));

        Assert.Null(status.Branch);
        Assert.Null(status.HeadSha);
        Assert.Empty(status.Entries);
    }

    [Fact]
    public void Status_PathReportedTwice_KeepsTrackedEntry()
    {
        var h = new string('a', 40);
        var output = Z(
            $"1 D. N... 100644 000000 000000 {h} {h} Directory.Build.props",
            "? Directory.Build.props");

        var status = GitParsers.ParseStatus(output);

        Assert.Equal([new StatusEntry("Directory.Build.props", null, ChangeKind.Deleted)], status.Entries);
    }

    [Fact]
    public void Numstat_ParsesRenameAndBinary()
    {
        var output = Z("5\t2\ta.cs", "-\t-\tx.png", "3\t1\t", "old name", "new name");

        var stats = GitParsers.ParseNumstat(output);

        Assert.Equal(new LineStat(5, 2, false), stats["a.cs"]);
        Assert.True(stats["x.png"].IsBinary);
        Assert.Equal(new LineStat(3, 1, false), stats["new name"]);
        Assert.False(stats.ContainsKey("old name"));
    }

    [Fact]
    public void NameStatus_ParsesRenameScore()
    {
        var entries = GitParsers.ParseNameStatus(Z("R087", "old", "new", "M", "m.cs", "D", "d.cs", "A", "a.cs", "T", "t.cs"));

        Assert.Equal(
            [
                new StatusEntry("new", "old", ChangeKind.Renamed),
                new StatusEntry("m.cs", null, ChangeKind.Modified),
                new StatusEntry("d.cs", null, ChangeKind.Deleted),
                new StatusEntry("a.cs", null, ChangeKind.Added),
                new StatusEntry("t.cs", null, ChangeKind.Modified),
            ],
            entries);
    }

    [Fact]
    public void Commits_ParsesMergeParents()
    {
        // git log --format appends a newline after each record
        var output = "c3\0p1 p2\01700000000\0Merge branch 'x'\0\np1\0\01600000000\0root\0\n";

        var commits = GitParsers.ParseCommits(output);

        Assert.Equal(2, commits.Count);
        Assert.Equal("c3", commits[0].Sha);
        Assert.Equal(["p1", "p2"], commits[0].Parents);
        Assert.Equal("Merge branch 'x'", commits[0].Subject);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), commits[0].Time);
        Assert.Empty(commits[1].Parents);
    }
}
