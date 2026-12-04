using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Git;

/// <summary>Where a repository lives.</summary>
public sealed record RepositoryLocation(string CommonDir, string MainPath, bool IsBare)
{
    /// <summary>Directory that stays valid: the main worktree, or the git directory of a bare repository (whose worktrees can be removed at any time).</summary>
    public string Anchor => IsBare ? CommonDir : MainPath;
}

/// <summary>Where a worktree changed one file, in the line numbers of the file as it was at the fork point.</summary>
/// <param name="MergeBase">Commit the line numbers refer to; runs from different fork points cannot be compared.</param>
/// <param name="Ranges">The changed runs of lines.</param>
public sealed record ChangedRegions(string MergeBase, IReadOnlyList<LineRange> Ranges);

/// <summary>Reads repository and worktree state through git without writing.</summary>
public sealed class RepositoryReader(GitRunner git)
{
    /// <summary>Maximum length of a worktree's change list.</summary>
    public const int MaxFiles = 2000;

    private const int MaxDiffChars = 500 * 1024;
    private const long MaxCountedBytes = 1024 * 1024;
    private const string EmptyTree = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";
    private const string CommitFormat = "--format=%H%x00%P%x00%ct%x00%s%x00";

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    // Last result per worktree: while status and the base commit are unchanged, no other command is needed
    private readonly ConcurrentDictionary<string, (string Key, WorktreeSnapshot Snapshot)> _cache = new();

    /// <summary>Locates the repository containing <paramref name="path"/>; null if it cannot be monitored.</summary>
    public async Task<RepositoryLocation?> LocateAsync(string path, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return null;

        var result = await git.RunAsync(path, ["rev-parse", "--path-format=absolute", "--git-common-dir"], ct);
        var commonDir = result.StdOut.Trim();
        if (result.ExitCode != 0 || commonDir.Length == 0)
            return null;

        var list = await git.RunCheckedAsync(path, ["worktree", "list", "--porcelain", "-z"], ct);
        var entries = GitParsers.ParseWorktreeList(list);
        // A bare repository can be monitored as long as it has a worktree
        var main = entries.FirstOrDefault(e => !e.IsBare);
        return main is null
            ? null
            : new RepositoryLocation(PathIds.Normalize(commonDir), PathIds.Normalize(main.Path), entries[0].IsBare);
    }

    /// <summary>Lists all non-bare worktrees, the main worktree first.</summary>
    public async Task<IReadOnlyList<WorktreeEntry>> ListWorktreesAsync(string repoPath, CancellationToken ct = default)
    {
        var output = await git.RunCheckedAsync(repoPath, ["worktree", "list", "--porcelain", "-z"], ct);
        return GitParsers.ParseWorktreeList(output)
            .Where(e => !e.IsBare)
            .Select(e => e with { Path = PathIds.Normalize(e.Path) })
            .ToList();
    }

    /// <summary>Picks the base branch in this order: preferred, origin/HEAD, main, master.</summary>
    public async Task<string?> ResolveBaseBranchAsync(string repoPath, string? preferred, CancellationToken ct = default) =>
        (await ResolveBaseAsync(repoPath, preferred, ct))?.Branch;

    /// <summary>
    /// Picks the base branch like <see cref="ResolveBaseBranchAsync"/> and returns its commit too,
    /// so the caller does not resolve the same reference again. origin/HEAD is only looked up when the preferred branch is unusable.
    /// </summary>
    public async Task<(string Branch, string Commit)?> ResolveBaseAsync(
        string repoPath, string? preferred, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(preferred) && await ResolveCommitAsync(repoPath, preferred, ct) is { } preferredCommit)
        {
            return (preferred, preferredCommit);
        }

        var origin = await git.RunAsync(repoPath, ["symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD"], ct);
        string?[] candidates = [origin.ExitCode == 0 ? origin.StdOut.Trim() : null, "main", "master"];

        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && await ResolveCommitAsync(repoPath, candidate, ct) is { } commit)
            {
                return (candidate, commit);
            }
        }

        return null;
    }

    /// <summary>Resolves a reference to a commit id.</summary>
    public async Task<string?> ResolveCommitAsync(string repoPath, string reference, CancellationToken ct = default)
    {
        var result = await git.RunAsync(repoPath, ["rev-parse", "--verify", "--quiet", "--end-of-options", reference + "^{commit}"], ct);
        return result.ExitCode == 0 ? result.StdOut.Trim() : null;
    }

    /// <summary>
    /// Compares a local branch with its upstream using the remote-tracking refs as they are now (nothing is fetched).
    /// </summary>
    /// <param name="repoPath">Any directory of the repository.</param>
    /// <param name="branch">Short branch name; a remote-tracking name such as <c>origin/main</c> has no upstream.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The comparison, or null when the branch has no upstream or the upstream was deleted.</returns>
    public async Task<RemoteSync?> ReadRemoteSyncAsync(string repoPath, string branch, CancellationToken ct = default)
    {
        var reference = $"refs/heads/{branch}";
        var output = await git.RunAsync(
            repoPath,
            ["for-each-ref", "--format=%(refname)%00%(upstream:short)%00%(upstream:track,nobracket)", reference],
            ct);
        if (output.ExitCode != 0)
        {
            return null;
        }

        // The pattern also matches branches below it (refs/heads/main/x), so pick the exact one
        foreach (var line in output.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.TrimEnd('\r').Split('\0');
            if (fields.Length == 3 && fields[0] == reference)
            {
                return GitParsers.ParseTrack(fields[1], fields[2]);
            }
        }

        return null;
    }

    /// <summary>Reads the state of a worktree; failures are recorded in the snapshot instead of thrown.</summary>
    /// <param name="baseCommit">Current commit of the base branch; when given, an unchanged worktree costs a single status call.</param>
    public async Task<WorktreeSnapshot> ReadWorktreeAsync(
        WorktreeEntry entry, bool isMain, string? baseBranch, IReadOnlyList<string> allWorktreePaths,
        CancellationToken ct = default, string? baseCommit = null)
    {
        var path = PathIds.Normalize(entry.Path);
        var empty = new WorktreeSnapshot(
            PathIds.For(path), path, Path.GetFileName(path), entry.Branch, entry.HeadSha, isMain, false,
            null, null, null, [], [], 0, null, false, null) with { IsLocked = entry.IsLocked };

        // Without .git, git would walk up and find another repository, so stop here
        var dotGit = Path.Combine(path, ".git");
        if (entry.IsPrunable || (!File.Exists(dotGit) && !Directory.Exists(dotGit)))
            return empty with { IsMissing = true };

        try
        {
            return await ReadPresentAsync(empty, baseBranch, baseCommit, NestedPrefixes(path, allWorktreePaths), ct);
        }
        catch (Exception e) when (e is GitException or IOException or UnauthorizedAccessException)
        {
            return Directory.Exists(path) ? empty with { Error = GitException.TextOf(e) } : empty with { IsMissing = true };
        }
    }

    /// <summary>
    /// Reads which lines of a file a worktree changed since it forked from the base branch, committed and uncommitted together.
    /// </summary>
    /// <param name="worktreePath">Directory of the worktree.</param>
    /// <param name="path">Path of the file relative to the worktree.</param>
    /// <param name="isUntracked">Whether git does not track the file; it then counts as changed throughout.</param>
    /// <param name="baseBranch">The base branch the fork point is taken from.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The changed runs, or null when they cannot be told (no HEAD, no common history, or too large a diff).</returns>
    public async Task<ChangedRegions?> ReadChangedRegionsAsync(
        string worktreePath, string path, bool isUntracked, string baseBranch, CancellationToken ct = default)
    {
        var head = await ResolveCommitAsync(worktreePath, "HEAD", ct);
        if (head is null || await MergeBaseAsync(worktreePath, baseBranch, head, ct) is not { } mergeBase)
        {
            return null;
        }

        if (isUntracked)
        {
            return new ChangedRegions(mergeBase, [LineRange.Everything]);
        }

        var result = await git.RunAsync(
            worktreePath,
            ["--literal-pathspecs", "diff", "-U0", "--no-ext-diff", "--no-textconv", "--no-color", "--no-renames", mergeBase, "--", path],
            ct, MaxDiffChars);
        // A failed git call may be transient, so it is thrown rather than answered with null, which callers may remember
        if (result.ExitCode != 0)
        {
            throw new GitException(UiText.Of(TextCodes.DiffReadFailed));
        }

        return result.Truncated
            ? null
            : new ChangedRegions(mergeBase, GitParsers.ParseOldRanges(result.StdOut));
    }

    /// <summary>Reads the commit graph along first parents.</summary>
    public async Task<IReadOnlyList<CommitNode>> ReadFirstParentGraphAsync(
        string repoPath, IReadOnlyList<string> tips, int max = 2000, CancellationToken ct = default)
    {
        if (tips.Count == 0)
            return [];

        var output = await git.RunCheckedAsync(
            repoPath,
            ["log", "--first-parent", "--topo-order", $"--max-count={max}", CommitFormat, "--end-of-options", .. tips.Distinct(), "--"],
            ct);
        return GitParsers.ParseCommits(output);
    }

    /// <summary>Reads the diff of a changed file.</summary>
    public async Task<FileDiff> ReadDiffAsync(
        string worktreePath, FileChange change, DiffScope scope, string? baseBranch, CancellationToken ct = default)
    {
        string[] options = ["--no-ext-diff", "--no-textconv", "--no-color"];
        List<string> args;

        if (change.Kind == ChangeKind.Untracked)
        {
            if (!File.Exists(Path.Combine(worktreePath, change.Path)))
                return new FileDiff(change.Path, false, false, []);
            args = ["diff", .. options, "--no-index", "--", "/dev/null", change.Path];
        }
        else
        {
            var head = await ResolveCommitAsync(worktreePath, "HEAD", ct);
            var from = head ?? EmptyTree;
            if (scope == DiffScope.Base && baseBranch is not null && head is not null)
                from = await MergeBaseAsync(worktreePath, baseBranch, head, ct) ?? head;

            args = ["--literal-pathspecs", "diff", .. options, "-M", from, "--"];
            if (change.OldPath is not null)
                args.Add(change.OldPath);
            args.Add(change.Path);
        }

        var result = await git.RunAsync(worktreePath, args, ct, MaxDiffChars);
        // --no-index exits with 1 when there are differences
        var failed = result.ExitCode != 0 && !(change.Kind == ChangeKind.Untracked && result.ExitCode == 1);
        return failed
            ? throw new GitException(UiText.Raw(result.StdErr.Trim()))
            : DiffParser.Parse(change.Path, result.StdOut, result.Truncated);
    }

    private async Task<WorktreeSnapshot> ReadPresentAsync(
        WorktreeSnapshot snapshot, string? baseBranch, string? baseCommit, IReadOnlyList<string> nested, CancellationToken ct)
    {
        var path = snapshot.Path;
        var output = await git.RunCheckedAsync(path, ["status", "--porcelain=v2", "--branch", "-z", "--untracked-files=all"], ct);
        var status = GitParsers.ParseStatus(output);
        var entries = status.Entries.Where(e => !IsNested(e.Path, nested)).ToList();

        // If there is a base branch but its commit is unknown, cache freshness cannot be judged
        // Fingerprint only the files that are shown, so cost does not grow with the number of untracked files
        var key = baseBranch is not null && baseCommit is null
            ? null
            : string.Join('\n', Listed(entries)
                .Select(e => Fingerprint(e.Kind, Path.Combine(path, e.Path)))
                .Prepend($"{snapshot.IsMain}|{snapshot.IsLocked}|{baseBranch}|{baseCommit}|{string.Join('|', nested)}|"
                    + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(output)))));
        if (key is not null && _cache.TryGetValue(path, out var cached) && cached.Key == key)
            return cached.Snapshot;

        CommitInfo? headInfo = null;
        if (status.HeadSha is not null)
        {
            var commit = GitParsers.ParseCommits(
                await git.RunCheckedAsync(path, ["log", "-1", CommitFormat, status.HeadSha, "--"], ct)).Single();
            headInfo = new CommitInfo(commit.Sha, commit.Subject, commit.Time);
        }

        var (uncommitted, omitted) = await DescribeAsync(path, entries, status.HeadSha ?? EmptyTree, ct);

        IReadOnlyList<FileChange> sinceBase = [];
        int? ahead = null, behind = null;
        if (baseBranch is not null && status.HeadSha is not null)
        {
            var counts = await git.RunAsync(
                path, ["rev-list", "--left-right", "--count", "--end-of-options", $"{baseBranch}...{status.HeadSha}", "--"], ct);
            var parts = counts.StdOut.Split('\t', StringSplitOptions.TrimEntries);
            if (counts.ExitCode == 0 && parts.Length == 2)
            {
                behind = int.Parse(parts[0]);
                ahead = int.Parse(parts[1]);
            }

            var mergeBase = await MergeBaseAsync(path, baseBranch, status.HeadSha, ct);
            if (mergeBase == status.HeadSha)
            {
                sinceBase = uncommitted;
            }
            else if (mergeBase is not null)
            {
                var tracked = GitParsers.ParseNameStatus(await git.RunCheckedAsync(
                    path, ["diff", "--name-status", "-z", "-M", "--no-ext-diff", "--no-textconv", mergeBase, "--"], ct));
                // With index refresh off, files with only a new timestamp are listed too; keep paths that are committed or reported by status
                var committed = GitParsers.ParseNameStatus(await git.RunCheckedAsync(
                    path, ["diff", "--name-status", "-z", "-M", "--no-ext-diff", "--no-textconv", mergeBase, status.HeadSha, "--"], ct));
                var real = committed.Concat(entries).Select(e => e.Path).ToHashSet(StringComparer.Ordinal);
                var combined = tracked
                    .Where(e => real.Contains(e.Path) && !IsNested(e.Path, nested))
                    .Concat(entries.Where(e => e.Kind == ChangeKind.Untracked))
                    .ToList();
                (sinceBase, var omittedSinceBase) = await DescribeAsync(path, combined, mergeBase, ct);
                omitted = Math.Max(omitted, omittedSinceBase);
            }
        }

        // Only a branch with nothing of its own can be "merged", so the reflog is read just for those
        var advanced = ahead == 0 && status.Branch is not null && status.HeadSha is not null
            && await BranchAdvancedAsync(path, status.Branch, status.HeadSha, ct);

        var lastActivity = uncommitted.Concat(sinceBase)
            .Select(f => ModifiedTime(Path.Combine(path, f.Path)))
            .Append(headInfo?.Time)
            .Max();

        var result = snapshot with
        {
            Branch = status.Branch,
            HeadSha = status.HeadSha,
            Head = headInfo,
            Ahead = ahead,
            Behind = behind,
            Uncommitted = uncommitted,
            SinceBase = sinceBase,
            OmittedFiles = omitted,
            LastActivity = lastActivity,
            Remote = status.Remote,
            BranchAdvanced = advanced,
        };
        if (key is not null)
            _cache[path] = (key, result);
        return result;
    }

    /// <summary>
    /// Whether work was done on a branch: its reflog holds a commit, cherry-pick, revert or rebase made on it.
    /// A branch that was only created, or only fast-forwarded by a pull or reset, never had work of its own,
    /// so being contained in the base branch says nothing about it having been merged.
    /// </summary>
    /// <param name="path">Directory of the worktree.</param>
    /// <param name="branch">Short branch name.</param>
    /// <param name="headSha">Current commit of the branch; it must differ from the commit the branch was created at.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when such an entry exists and the branch moved since creation; false otherwise or when there is no reflog.</returns>
    private async Task<bool> BranchAdvancedAsync(string path, string branch, string headSha, CancellationToken ct)
    {
        var result = await git.RunAsync(path, ["reflog", "show", "--format=%H %gs", $"refs/heads/{branch}", "--"], ct);
        if (result.ExitCode != 0)
        {
            return false;
        }

        // Newest first, so the creation is on the last line
        var lines = result.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0 || lines[^1].Split(' ', 2)[0] == headSha)
        {
            return false;
        }

        return lines.Any(line =>
        {
            var subject = line.Split(' ', 2) is [_, var text] ? text : "";
            return subject.StartsWith("commit", StringComparison.Ordinal)
                || subject.StartsWith("cherry-pick", StringComparison.Ordinal)
                || subject.StartsWith("revert", StringComparison.Ordinal)
                || subject.StartsWith("rebase", StringComparison.Ordinal);
        });
    }

    private async Task<(IReadOnlyList<FileChange> Files, int Omitted)> DescribeAsync(
        string root, IReadOnlyList<StatusEntry> entries, string from, CancellationToken ct)
    {
        if (entries.Count == 0)
            return ([], 0);

        var listed = Listed(entries);
        var stats = listed.Any(e => e.Kind != ChangeKind.Untracked)
            ? GitParsers.ParseNumstat(await git.RunCheckedAsync(
                root, ["diff", "--numstat", "-z", "-M", "--no-ext-diff", "--no-textconv", from, "--"], ct))
            : new Dictionary<string, LineStat>();

        var files = listed.Select(entry =>
        {
            var full = Path.Combine(root, entry.Path);
            var stat = entry.Kind == ChangeKind.Untracked
                ? CountLines(full)
                : stats.GetValueOrDefault(entry.Path) ?? new LineStat(0, 0, false);
            return new FileChange(
                entry.Path, entry.OldPath, entry.Kind, stat.Added, stat.Removed, stat.IsBinary, Fingerprint(entry.Kind, full));
        }).ToList();

        return (files, entries.Count - files.Count);
    }

    // Over the limit, keep tracked changes first so untracked dependency files cannot crowd them out; result stays ordered by path
    private static List<StatusEntry> Listed(IReadOnlyList<StatusEntry> entries) =>
        entries
            .OrderBy(e => e.Kind == ChangeKind.Untracked)
            .ThenBy(e => e.Path, StringComparer.Ordinal)
            .Take(MaxFiles)
            .OrderBy(e => e.Path, StringComparer.Ordinal)
            .ToList();

    private async Task<string?> MergeBaseAsync(string path, string baseBranch, string head, CancellationToken ct)
    {
        var result = await git.RunAsync(path, ["merge-base", "--end-of-options", baseBranch, head], ct);
        return result.ExitCode == 0 ? result.StdOut.Trim() : null;
    }

    private static LineStat CountLines(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxCountedBytes)
                return new LineStat(0, 0, false);

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            var bytes = copy.GetBuffer().AsSpan(0, (int)copy.Length);
            if (bytes[..Math.Min(bytes.Length, 8000)].Contains((byte)0))
                return new LineStat(0, 0, true);

            var lines = bytes.Count((byte)'\n');
            if (bytes.Length > 0 && bytes[^1] != (byte)'\n')
                lines++;
            return new LineStat(lines, 0, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The file is being written or deleted; the next refresh will catch up
            return new LineStat(0, 0, false);
        }
    }

    private static string Fingerprint(ChangeKind kind, string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? $"{kind}:{info.Length}:{info.LastWriteTimeUtc.Ticks}" : $"{kind}:-";
    }

    private static DateTimeOffset? ModifiedTime(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new DateTimeOffset(info.LastWriteTimeUtc) : null;
    }

    private static IReadOnlyList<string> NestedPrefixes(string root, IReadOnlyList<string> allWorktreePaths) =>
        allWorktreePaths
            .Select(PathIds.Normalize)
            .Where(p => p.StartsWith(root + Path.DirectorySeparatorChar, PathComparison))
            .Select(p => Path.GetRelativePath(root, p).Replace('\\', '/') + "/")
            .ToList();

    private static bool IsNested(string relativePath, IReadOnlyList<string> prefixes) =>
        prefixes.Any(p => (relativePath.TrimEnd('/') + "/").StartsWith(p, PathComparison));
}
