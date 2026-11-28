using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Git;

/// <summary>仓库定位信息。</summary>
public sealed record RepositoryLocation(string CommonDir, string MainPath, bool IsBare)
{
    /// <summary>长期有效的仓库目录：普通仓库是主 worktree，裸仓库是 git 目录（其 worktree 随时可能被删）。</summary>
    public string Anchor => IsBare ? CommonDir : MainPath;
}

/// <summary>通过 git 只读地获取仓库与 worktree 状态。</summary>
public sealed class RepositoryReader(GitRunner git)
{
    /// <summary>单个 worktree 改动列表的上限。</summary>
    public const int MaxFiles = 2000;

    private const int MaxDiffChars = 500 * 1024;
    private const long MaxCountedBytes = 1024 * 1024;
    private const string EmptyTree = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";
    private const string CommitFormat = "--format=%H%x00%P%x00%ct%x00%s%x00";

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    // 按 worktree 缓存上次结果：status 与基准提交都没变时不必再跑其他命令
    private readonly ConcurrentDictionary<string, (string Key, WorktreeSnapshot Snapshot)> _cache = new();

    /// <summary>定位 <paramref name="path"/> 所属仓库；不是可监控的仓库时返回 null。</summary>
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
        // 裸仓库只要挂着 worktree 就可以监控
        var main = entries.FirstOrDefault(e => !e.IsBare);
        return main is null
            ? null
            : new RepositoryLocation(PathIds.Normalize(commonDir), PathIds.Normalize(main.Path), entries[0].IsBare);
    }

    /// <summary>列出全部非裸 worktree，主 worktree 在首位。</summary>
    public async Task<IReadOnlyList<WorktreeEntry>> ListWorktreesAsync(string repoPath, CancellationToken ct = default)
    {
        var output = await git.RunCheckedAsync(repoPath, ["worktree", "list", "--porcelain", "-z"], ct);
        return GitParsers.ParseWorktreeList(output)
            .Where(e => !e.IsBare)
            .Select(e => e with { Path = PathIds.Normalize(e.Path) })
            .ToList();
    }

    /// <summary>按 指定值 → origin/HEAD → main → master 的顺序选择基准分支。</summary>
    public async Task<string?> ResolveBaseBranchAsync(string repoPath, string? preferred, CancellationToken ct = default)
    {
        var origin = await git.RunAsync(repoPath, ["symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD"], ct);
        string?[] candidates = [preferred, origin.ExitCode == 0 ? origin.StdOut.Trim() : null, "main", "master"];

        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && await ResolveCommitAsync(repoPath, candidate, ct) is not null)
                return candidate;
        }

        return null;
    }

    /// <summary>把引用解析为提交号。</summary>
    public async Task<string?> ResolveCommitAsync(string repoPath, string reference, CancellationToken ct = default)
    {
        var result = await git.RunAsync(repoPath, ["rev-parse", "--verify", "--quiet", "--end-of-options", reference + "^{commit}"], ct);
        return result.ExitCode == 0 ? result.StdOut.Trim() : null;
    }

    /// <summary>读取一个 worktree 的状态；失败记录在快照里而不抛出。</summary>
    /// <param name="baseCommit">基准分支当前的提交号；提供后未变化的 worktree 只需运行一次 status。</param>
    public async Task<WorktreeSnapshot> ReadWorktreeAsync(
        WorktreeEntry entry, bool isMain, string? baseBranch, IReadOnlyList<string> allWorktreePaths,
        CancellationToken ct = default, string? baseCommit = null)
    {
        var path = PathIds.Normalize(entry.Path);
        var empty = new WorktreeSnapshot(
            PathIds.For(path), path, Path.GetFileName(path), entry.Branch, entry.HeadSha, isMain, false,
            null, null, null, [], [], 0, null, false, null);

        // 缺少 .git 时 git 会向上找到别的仓库，必须先拦下
        var dotGit = Path.Combine(path, ".git");
        if (entry.IsPrunable || (!File.Exists(dotGit) && !Directory.Exists(dotGit)))
            return empty with { IsMissing = true };

        try
        {
            return await ReadPresentAsync(empty, baseBranch, baseCommit, NestedPrefixes(path, allWorktreePaths), ct);
        }
        catch (Exception e) when (e is GitException or IOException or UnauthorizedAccessException)
        {
            return Directory.Exists(path) ? empty with { Error = e.Message } : empty with { IsMissing = true };
        }
    }

    /// <summary>沿第一父提交读取提交图。</summary>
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

    /// <summary>读取一个改动文件的 diff。</summary>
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
        // --no-index 在存在差异时以 1 退出
        var failed = result.ExitCode != 0 && !(change.Kind == ChangeKind.Untracked && result.ExitCode == 1);
        return failed
            ? throw new GitException(result.StdErr.Trim())
            : DiffParser.Parse(change.Path, result.StdOut, result.Truncated);
    }

    private async Task<WorktreeSnapshot> ReadPresentAsync(
        WorktreeSnapshot snapshot, string? baseBranch, string? baseCommit, IReadOnlyList<string> nested, CancellationToken ct)
    {
        var path = snapshot.Path;
        var output = await git.RunCheckedAsync(path, ["status", "--porcelain=v2", "--branch", "-z", "--untracked-files=all"], ct);
        var status = GitParsers.ParseStatus(output);
        var entries = status.Entries.Where(e => !IsNested(e.Path, nested)).ToList();

        // 有基准分支却不知道它指向哪里时，无法判断缓存是否过期
        // 只为会展示的文件取指纹，大量未跟踪文件时开销不随总数增长
        var key = baseBranch is not null && baseCommit is null
            ? null
            : string.Join('\n', Listed(entries)
                .Select(e => Fingerprint(e.Kind, Path.Combine(path, e.Path)))
                .Prepend($"{snapshot.IsMain}|{baseBranch}|{baseCommit}|{string.Join('|', nested)}|"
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
                // 关闭索引刷新后，仅时间戳变化的文件也会被列出；只保留已提交或 status 认定改动过的路径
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
        };
        if (key is not null)
            _cache[path] = (key, result);
        return result;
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

    // 超出上限时优先保留已跟踪的改动，避免被依赖目录里的未跟踪文件挤掉；结果仍按路径排序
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
            // 文件正被写入或删除，下一轮刷新会补上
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
