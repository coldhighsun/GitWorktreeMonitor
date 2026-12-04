using System.Security.Cryptography;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Testing;

namespace GitWorktreeMonitor.Git.Tests;

public class RepositoryReaderTests
{
    private readonly RepositoryReader _reader = new(new GitRunner());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<IReadOnlyList<WorktreeSnapshot>> ReadAllAsync(string repo, string? baseBranch = "main")
    {
        var entries = await _reader.ListWorktreesAsync(repo, Ct);
        var paths = entries.Select(e => e.Path).ToList();
        var result = new List<WorktreeSnapshot>();
        for (var i = 0; i < entries.Count; i++)
            result.Add(await _reader.ReadWorktreeAsync(entries[i], i == 0, baseBranch, paths, Ct));
        return result;
    }

    [Fact]
    public async Task Locate_FromLinkedWorktree_ResolvesSameCommonDir()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");

        var fromMain = await _reader.LocateAsync(repo.Root, Ct);
        var fromLinked = await _reader.LocateAsync(linked, Ct);

        Assert.NotNull(fromMain);
        Assert.Equal(fromMain, fromLinked);
        Assert.Equal(PathIds.Normalize(repo.Root), fromMain.MainPath);
    }

    [Fact]
    public async Task Locate_NotRepositoryOrBareOrMissing_ReturnsNull()
    {
        using var repo = await TestRepo.CreateAsync();
        var plain = Directory.CreateDirectory(Path.Combine(repo.Container, "plain")).FullName;
        var bare = Directory.CreateDirectory(Path.Combine(repo.Container, "bare.git")).FullName;
        await repo.GitAsync(bare, "init", "--bare");

        Assert.Null(await _reader.LocateAsync(plain, Ct));
        Assert.Null(await _reader.LocateAsync(bare, Ct));
        Assert.Null(await _reader.LocateAsync(Path.Combine(repo.Container, "nope"), Ct));
    }

    [Fact]
    public async Task ResolveBaseBranch_FallsBackToMain()
    {
        using var repo = await TestRepo.CreateAsync();

        Assert.Equal("main", await _reader.ResolveBaseBranchAsync(repo.Root, null, Ct));
        Assert.Equal("main", await _reader.ResolveBaseBranchAsync(repo.Root, "no-such-branch", Ct));
        Assert.Equal("main", await _reader.ResolveBaseBranchAsync(repo.Root, "--all", Ct));
    }

    [Fact]
    public async Task ResolveBase_PreferredBranchValid_ReturnsCommitInOneGitCall()
    {
        using var repo = await TestRepo.CreateAsync();
        var git = new GitRunner();
        var reader = new RepositoryReader(git);
        var expected = (await git.RunCheckedAsync(repo.Root, ["rev-parse", "main"], Ct)).Trim();

        var before = git.Invocations;
        var resolved = await reader.ResolveBaseAsync(repo.Root, "main", Ct);

        Assert.Equal(("main", expected), resolved);
        // Only one rev-parse: origin/HEAD is not looked up and the commit is not resolved a second time
        Assert.Equal(1, git.Invocations - before);
    }

    [Fact]
    public async Task ResolveBase_PreferredBranchMissing_FallsBackAndReturnsCommit()
    {
        using var repo = await TestRepo.CreateAsync();
        var git = new GitRunner();
        var reader = new RepositoryReader(git);
        var expected = (await git.RunCheckedAsync(repo.Root, ["rev-parse", "main"], Ct)).Trim();

        Assert.Equal(("main", expected), await reader.ResolveBaseAsync(repo.Root, "no-such-branch", Ct));
        Assert.Equal(("main", expected), await reader.ResolveBaseAsync(repo.Root, null, Ct));
    }

    // Gives main an upstream origin/main backed by a local bare repository, in sync with it
    private static async Task AddRemoteAsync(TestRepo repo)
    {
        var bare = Path.Combine(repo.Container, "origin.git");
        await repo.GitAsync(repo.Container, "clone", "--bare", repo.Root, bare);
        await repo.GitAsync(repo.Root, "remote", "add", "origin", bare);
        await repo.GitAsync(repo.Root, "fetch", "origin");
        await repo.GitAsync(repo.Root, "branch", "--set-upstream-to=origin/main", "main");
    }

    [Fact]
    public async Task ReadRemoteSync_InSyncAheadAndBehind()
    {
        using var repo = await TestRepo.CreateAsync();
        await AddRemoteAsync(repo);

        Assert.Equal(new RemoteSync("origin/main", 0, 0), await _reader.ReadRemoteSyncAsync(repo.Root, "main", Ct));

        repo.Write("local.txt", "x\n");
        await repo.CommitAllAsync("local");
        Assert.Equal(new RemoteSync("origin/main", 1, 0), await _reader.ReadRemoteSyncAsync(repo.Root, "main", Ct));

        // Publish the commit, then drop it locally so the remote is one commit ahead
        await repo.GitAsync(repo.Root, "push", "origin", "main");
        await repo.GitAsync(repo.Root, "reset", "--hard", "HEAD~1");
        Assert.Equal(new RemoteSync("origin/main", 0, 1), await _reader.ReadRemoteSyncAsync(repo.Root, "main", Ct));
    }

    [Fact]
    public async Task ReadRemoteSync_NoUpstreamOrNotALocalBranch_ReturnsNull()
    {
        using var repo = await TestRepo.CreateAsync();

        Assert.Null(await _reader.ReadRemoteSyncAsync(repo.Root, "main", Ct));
        Assert.Null(await _reader.ReadRemoteSyncAsync(repo.Root, "no-such-branch", Ct));

        await AddRemoteAsync(repo);
        // A remote-tracking name is not a local branch, and a prefix of a branch name must not match it
        Assert.Null(await _reader.ReadRemoteSyncAsync(repo.Root, "origin/main", Ct));
        Assert.Null(await _reader.ReadRemoteSyncAsync(repo.Root, "mai", Ct));
    }

    [Fact]
    public async Task ReadRemoteSync_UpstreamDeleted_ReturnsNull()
    {
        using var repo = await TestRepo.CreateAsync();
        await AddRemoteAsync(repo);
        await repo.GitAsync(repo.Root, "update-ref", "-d", "refs/remotes/origin/main");

        Assert.Null(await _reader.ReadRemoteSyncAsync(repo.Root, "main", Ct));
    }

    [Fact]
    public async Task Read_WorktreeWithUpstream_ReportsRemoteSync()
    {
        using var repo = await TestRepo.CreateAsync();
        await AddRemoteAsync(repo);
        repo.Write("local.txt", "x\n");
        await repo.CommitAllAsync("local");

        var main = Assert.Single(await ReadAllAsync(repo.Root));

        Assert.Equal(new RemoteSync("origin/main", 1, 0), main.Remote);
    }

    [Fact]
    public async Task Read_FreshWorktreeWhileBaseMovesOn_IsNotAdvanced()
    {
        using var repo = await TestRepo.CreateAsync();
        await repo.AddWorktreeAsync("wt", "feat/a");
        repo.Write("other.txt", "y\n");
        await repo.CommitAllAsync("on main");

        var worktree = (await ReadAllAsync(repo.Root))[1];

        Assert.Equal(0, worktree.Ahead);
        Assert.Equal(1, worktree.Behind);
        Assert.False(worktree.BranchAdvanced);
    }

    [Fact]
    public async Task Read_BranchMergedIntoBase_IsAdvancedAndNotAhead()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        repo.Write("feature.txt", "x\n", linked);
        await repo.CommitAllAsync("feature", linked);
        await repo.GitAsync(repo.Root, "merge", "feat/a");

        var worktree = (await ReadAllAsync(repo.Root))[1];

        Assert.Equal(0, worktree.Ahead);
        Assert.True(worktree.BranchAdvanced);
    }

    [Fact]
    public async Task Read_BranchOnlyFastForwardedToBase_IsNotAdvanced()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        repo.Write("other.txt", "y\n");
        await repo.CommitAllAsync("on main");
        await repo.GitAsync(linked, "merge", "--ff-only", "main");

        var worktree = (await ReadAllAsync(repo.Root))[1];

        Assert.Equal(0, worktree.Ahead);
        Assert.False(worktree.BranchAdvanced);
    }

    [Fact]
    public async Task Read_BranchWithOwnCommits_IsNotChecked()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        repo.Write("feature.txt", "x\n", linked);
        await repo.CommitAllAsync("feature", linked);

        var worktree = (await ReadAllAsync(repo.Root))[1];

        Assert.Equal(1, worktree.Ahead);
        Assert.False(worktree.BranchAdvanced);
    }

    [Fact]
    public async Task Read_LockedWorktree_ReportsLock()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        await repo.GitAsync(repo.Root, "worktree", "lock", linked);

        var worktrees = await ReadAllAsync(repo.Root);

        Assert.False(worktrees[0].IsLocked);
        Assert.True(worktrees[1].IsLocked);
    }

    [Fact]
    public async Task Read_ReportsUntrackedRenamedAndChinesePaths()
    {
        using var repo = await TestRepo.CreateAsync();
        repo.Write("old name.txt", "1\n2\n3\n4\n5\n");
        await repo.CommitAllAsync("add");
        await repo.GitAsync(repo.Root, "mv", "old name.txt", "new name.txt");
        repo.Write("目录 a/新 文件.txt", "甲\n乙");

        var main = Assert.Single(await ReadAllAsync(repo.Root));

        var untracked = main.Uncommitted.Single(f => f.Path == "目录 a/新 文件.txt");
        Assert.Equal(ChangeKind.Untracked, untracked.Kind);
        Assert.Equal(2, untracked.Added);
        var renamed = main.Uncommitted.Single(f => f.Path == "new name.txt");
        Assert.Equal(ChangeKind.Renamed, renamed.Kind);
        Assert.Equal("old name.txt", renamed.OldPath);
        Assert.NotNull(main.LastActivity);
        Assert.Equal("add", main.Head!.Subject);
    }

    [Fact]
    public async Task Read_AheadBehindAndSinceBase()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        repo.Write("feature.txt", "x\n", linked);
        await repo.CommitAllAsync("feature", linked);
        repo.Write("other.txt", "y\n");
        await repo.CommitAllAsync("on main");

        var worktree = (await ReadAllAsync(repo.Root))[1];

        Assert.Equal("feat/a", worktree.Branch);
        Assert.Equal(1, worktree.Ahead);
        Assert.Equal(1, worktree.Behind);
        Assert.Empty(worktree.Uncommitted);
        var change = Assert.Single(worktree.SinceBase);
        Assert.Equal("feature.txt", change.Path);
        Assert.Equal(1, change.Added);
    }

    [Fact]
    public async Task Read_WithoutBase_HasNoAheadBehind()
    {
        using var repo = await TestRepo.CreateAsync();

        var main = Assert.Single(await ReadAllAsync(repo.Root, null));

        Assert.Null(main.Ahead);
        Assert.Null(main.Behind);
        Assert.Empty(main.SinceBase);
    }

    [Fact]
    public async Task Read_NestedWorktreeExcludedFromParent()
    {
        using var repo = await TestRepo.CreateAsync();
        var nested = Path.Combine(repo.Root, ".claude", "worktrees", "x");
        await repo.GitAsync(repo.Root, "worktree", "add", "-b", "feat/x", nested);
        repo.Write("inside.txt", "z\n", nested);

        var all = await ReadAllAsync(repo.Root);

        Assert.Empty(all[0].Uncommitted);
        Assert.Empty(all[0].SinceBase);
        Assert.Equal("inside.txt", Assert.Single(all[1].Uncommitted).Path);
    }

    [Fact]
    public async Task Read_Detached()
    {
        using var repo = await TestRepo.CreateAsync();
        await repo.GitAsync(repo.Root, "checkout", "--detach");

        var main = Assert.Single(await ReadAllAsync(repo.Root));

        Assert.Null(main.Branch);
        Assert.NotNull(main.HeadSha);
        Assert.Null(main.Error);
    }

    [Fact]
    public async Task MissingWorktree_IsFlagged_OthersStillRead()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        var entries = await _reader.ListWorktreesAsync(repo.Root, Ct);
        File.SetAttributes(Path.Combine(linked, ".git"), FileAttributes.Normal);
        Directory.Delete(linked, true);

        var paths = entries.Select(e => e.Path).ToList();
        var main = await _reader.ReadWorktreeAsync(entries[0], true, "main", paths, Ct);
        var gone = await _reader.ReadWorktreeAsync(entries[1], false, "main", paths, Ct);

        Assert.True(gone.IsMissing);
        Assert.False(main.IsMissing);
        Assert.Null(main.Error);
    }

    [Fact]
    public async Task UnbornHead_ListsUntracked()
    {
        using var repo = await TestRepo.CreateAsync(initialCommit: false);
        repo.Write("a.txt", "a\n");
        repo.Write("staged.txt", "s\n");
        await repo.GitAsync(repo.Root, "add", "staged.txt");

        var main = Assert.Single(await ReadAllAsync(repo.Root, null));

        Assert.Null(main.Error);
        Assert.Null(main.HeadSha);
        Assert.Equal(["a.txt", "staged.txt"], main.Uncommitted.Select(f => f.Path));
        Assert.Equal(1, main.Uncommitted[1].Added);
        var diff = await _reader.ReadDiffAsync(repo.Root, main.Uncommitted[1], DiffScope.Uncommitted, null, Ct);
        Assert.Single(diff.Hunks);
    }

    [Fact]
    public async Task HugeUntracked_IsCapped()
    {
        using var repo = await TestRepo.CreateAsync();
        for (var i = 0; i < 2005; i++)
            repo.Write($"dep/{i:D5}.txt", "x\n");

        var main = Assert.Single(await ReadAllAsync(repo.Root));

        Assert.Equal(2000, main.Uncommitted.Count);
        Assert.Equal(5, main.OmittedFiles);
    }

    [Fact]
    public async Task Read_BinaryAndLargeUntrackedFilesAreNotLineCounted()
    {
        using var repo = await TestRepo.CreateAsync();
        File.WriteAllBytes(Path.Combine(repo.Root, "blob.bin"), [1, 0, 2, 10]);
        repo.Write("big.txt", string.Concat(Enumerable.Repeat("0123456789\n", 120_000)));

        var main = Assert.Single(await ReadAllAsync(repo.Root));

        Assert.True(main.Uncommitted.Single(f => f.Path == "blob.bin").IsBinary);
        Assert.Equal(0, main.Uncommitted.Single(f => f.Path == "big.txt").Added);
    }

    [Fact]
    public async Task Diff_UntrackedAndTruncated()
    {
        using var repo = await TestRepo.CreateAsync();
        repo.Write("new [1].txt", "a\nb\n");
        repo.Write("readme.txt", string.Concat(Enumerable.Repeat("0123456789012345678\n", 31_000)));
        var main = Assert.Single(await ReadAllAsync(repo.Root));

        var added = await _reader.ReadDiffAsync(repo.Root, main.Uncommitted.Single(f => f.Path == "new [1].txt"), DiffScope.Uncommitted, "main", Ct);
        var large = await _reader.ReadDiffAsync(repo.Root, main.Uncommitted.Single(f => f.Path == "readme.txt"), DiffScope.Base, "main", Ct);

        Assert.All(Assert.Single(added.Hunks).Lines, l => Assert.Equal(DiffLineKind.Added, l.Kind));
        Assert.True(large.IsTruncated);
        Assert.NotEmpty(large.Hunks);
    }

    [Fact]
    public async Task Graph_FollowsFirstParents()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        await repo.CommitAllAsync("feature", linked);
        var tip = await _reader.ResolveCommitAsync(repo.Root, "feat/a", Ct);
        var main = await _reader.ResolveCommitAsync(repo.Root, "main", Ct);

        var graph = await _reader.ReadFirstParentGraphAsync(repo.Root, [tip!, main!], ct: Ct);

        Assert.Equal(2, graph.Count);
        Assert.Equal(main, graph.Single(c => c.Sha == tip).Parents.Single());
    }

    [Fact]
    public async Task Read_TouchedButUnchangedFile_NotReportedSinceBase()
    {
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        repo.Write("feature.txt", "x\n", linked);
        await repo.CommitAllAsync("feature", linked);
        File.SetLastWriteTimeUtc(Path.Combine(linked, "readme.txt"), DateTime.UtcNow.AddMinutes(5));

        var worktree = (await ReadAllAsync(repo.Root))[1];

        Assert.Equal("feature.txt", Assert.Single(worktree.SinceBase).Path);
    }

    [Fact]
    public async Task Read_ModeOnlyChange_ReportsModifiedWithZeroLines()
    {
        using var repo = await TestRepo.CreateAsync();
        await repo.GitAsync(repo.Root, "update-index", "--chmod=+x", "readme.txt");

        var worktree = (await ReadAllAsync(repo.Root))[0];

        var file = Assert.Single(worktree.Uncommitted);
        Assert.Equal("readme.txt", file.Path);
        Assert.Equal(ChangeKind.Modified, file.Kind);
        Assert.Equal(0, file.Added);
        Assert.Equal(0, file.Removed);
        Assert.False(file.IsBinary);
    }

    [Fact]
    public async Task Read_Unchanged_CostsOneGitCallAndRereadsOnAnyChange()
    {
        var git = new GitRunner();
        var reader = new RepositoryReader(git);
        using var repo = await TestRepo.CreateAsync();
        var linked = await repo.AddWorktreeAsync("wt", "feat/a");
        repo.Write("feature.txt", "x\n", linked);
        await repo.CommitAllAsync("feature", linked);
        repo.Write("draft.txt", "1\n", linked);
        var entry = (await reader.ListWorktreesAsync(repo.Root, Ct))[1];

        async Task<(WorktreeSnapshot Snapshot, long Calls)> ReadAsync()
        {
            var main = await reader.ResolveCommitAsync(repo.Root, "main", Ct);
            var before = git.Invocations;
            var snapshot = await reader.ReadWorktreeAsync(entry, false, "main", [entry.Path], Ct, main);
            return (snapshot, git.Invocations - before);
        }

        var first = await ReadAsync();
        var second = await ReadAsync();

        Assert.Equal(1, second.Calls);
        Assert.Equal(first.Snapshot, second.Snapshot);

        repo.Write("draft.txt", "1\n2\n", linked);
        var edited = await ReadAsync();
        Assert.Equal(2, edited.Snapshot.Uncommitted.Single().Added);

        repo.Write("on-main.txt", "m\n");
        await repo.CommitAllAsync("main moves");
        var moved = await ReadAsync();
        Assert.Equal(1, moved.Snapshot.Behind);

        await repo.CommitAllAsync("draft", linked);
        var committed = await ReadAsync();
        Assert.Empty(committed.Snapshot.Uncommitted);
        Assert.Equal(2, committed.Snapshot.Ahead);
    }

    [Fact]
    public async Task HugeUntracked_KeepsTrackedChangesListed()
    {
        using var repo = await TestRepo.CreateAsync();
        repo.Write("src/app.txt", "a\n");
        await repo.CommitAllAsync("app");
        repo.Write("src/app.txt", "b\n");
        for (var i = 0; i < 2005; i++)
            repo.Write($"deps/{i:D5}.js", "x\n");

        var main = Assert.Single(await ReadAllAsync(repo.Root));

        Assert.Equal(2000, main.Uncommitted.Count);
        Assert.Equal(6, main.OmittedFiles);
        Assert.Contains(main.Uncommitted, f => f.Path == "src/app.txt");
        Assert.Equal(main.Uncommitted.Select(f => f.Path).Order(StringComparer.Ordinal), main.Uncommitted.Select(f => f.Path));
    }

    [Fact]
    public async Task Read_Unchanged_IgnoresFilesBeyondTheCap()
    {
        var git = new GitRunner();
        var reader = new RepositoryReader(git);
        using var repo = await TestRepo.CreateAsync();
        for (var i = 0; i < 2005; i++)
            repo.Write($"deps/{i:D5}.js", "x\n");
        var entry = (await reader.ListWorktreesAsync(repo.Root, Ct))[0];
        var main = await reader.ResolveCommitAsync(repo.Root, "main", Ct);
        await reader.ReadWorktreeAsync(entry, true, "main", [entry.Path], Ct, main);

        // Files beyond the limit are not shown and should not be fingerprinted either
        repo.Write("deps/02004.js", "changed content\n");
        var before = git.Invocations;
        await reader.ReadWorktreeAsync(entry, true, "main", [entry.Path], Ct, main);

        Assert.Equal(1, git.Invocations - before);
    }

    [Fact]
    public async Task BareRepositoryWithWorktrees_IsMonitorable()
    {
        using var repo = await TestRepo.CreateAsync();
        var bare = Path.Combine(repo.Container, "proj.git");
        await repo.GitAsync(repo.Container, "clone", "--bare", repo.Root, bare);
        var linked = Path.Combine(repo.Container, "bwt");
        await repo.GitAsync(bare, "worktree", "add", "-b", "feat/b", linked);

        var fromWorktree = await _reader.LocateAsync(linked, Ct);
        var fromBare = await _reader.LocateAsync(bare, Ct);

        Assert.NotNull(fromWorktree);
        Assert.Equal(fromWorktree, fromBare);
        Assert.True(fromWorktree.IsBare);
        Assert.Equal(PathIds.Normalize(bare), fromWorktree.Anchor);
        Assert.Equal(PathIds.Normalize(linked), Assert.Single(await _reader.ListWorktreesAsync(fromWorktree.Anchor, Ct)).Path);
    }

    [Fact]
    public async Task UserConfig_DoesNotLeakIntoOutput()
    {
        var git = new GitRunner();
        var reader = new RepositoryReader(git);
        using var repo = await TestRepo.CreateAsync();
        await repo.GitAsync(repo.Root, "config", "log.showSignature", "true");
        await repo.GitAsync(repo.Root, "config", "diff.suppressBlankEmpty", "true");
        repo.Write("blank.txt", "a\n\nb\n");
        await repo.CommitAllAsync("blank");
        repo.Write("blank.txt", "a\n\nB\n");

        var signature = await git.RunAsync(repo.Root, ["config", "--get", "log.showSignature"], Ct);
        var diff = await reader.ReadDiffAsync(
            repo.Root, new FileChange("blank.txt", null, ChangeKind.Modified, 1, 1, false, ""), DiffScope.Uncommitted, "main", Ct);

        Assert.Equal("false", signature.StdOut.Trim());
        var lines = Assert.Single(diff.Hunks).Lines;
        Assert.Contains(new DiffLine(DiffLineKind.Context, 2, 2, ""), lines);
        Assert.Contains(new DiffLine(DiffLineKind.Added, null, 3, "B"), lines);
    }

    [Fact]
    public async Task Read_DoesNotRewriteIndex()
    {
        using var repo = await TestRepo.CreateAsync();
        // Change only the mtime so git considers the stat data in the index stale
        File.SetLastWriteTimeUtc(Path.Combine(repo.Root, "readme.txt"), DateTime.UtcNow.AddMinutes(5));
        var index = Path.Combine(repo.Root, ".git", "index");
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(index)));
        var time = File.GetLastWriteTimeUtc(index);

        var main = Assert.Single(await ReadAllAsync(repo.Root));
        await _reader.ReadDiffAsync(repo.Root, new FileChange("readme.txt", null, ChangeKind.Modified, 0, 0, false, ""), DiffScope.Base, "main", Ct);

        Assert.Empty(main.Uncommitted);
        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(index))));
        Assert.Equal(time, File.GetLastWriteTimeUtc(index));
    }
}
