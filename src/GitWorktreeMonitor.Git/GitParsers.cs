using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Git;

/// <summary><c>git worktree list</c> 中的一项。</summary>
public sealed record WorktreeEntry(string Path, string? HeadSha, string? Branch, bool IsBare, bool IsDetached, bool IsPrunable);

/// <summary>一条文件状态。</summary>
public sealed record StatusEntry(string Path, string? OldPath, ChangeKind Kind);

/// <summary><c>git status</c> 的解析结果。</summary>
public sealed record StatusResult(string? Branch, string? HeadSha, IReadOnlyList<StatusEntry> Entries);

/// <summary>单个文件的增删行数。</summary>
public sealed record LineStat(int Added, int Removed, bool IsBinary);

/// <summary>提交图中的一个提交。</summary>
public sealed record CommitNode(string Sha, IReadOnlyList<string> Parents, string Subject, DateTimeOffset Time);

/// <summary>git 机器可读输出（<c>-z</c>）的解析器。</summary>
public static class GitParsers
{
    /// <summary>解析 <c>worktree list --porcelain -z</c>。</summary>
    public static IReadOnlyList<WorktreeEntry> ParseWorktreeList(string output)
    {
        var result = new List<WorktreeEntry>();
        string? path = null, head = null, branch = null;
        bool bare = false, detached = false, prunable = false;

        void Flush()
        {
            if (path is not null)
                result.Add(new WorktreeEntry(path, head, branch, bare, detached, prunable));
            path = head = branch = null;
            bare = detached = prunable = false;
        }

        foreach (var line in output.Split('\0'))
        {
            if (line.Length == 0)
            {
                Flush();
                continue;
            }

            var (key, value) = SplitFirst(line);
            switch (key)
            {
                case "worktree": path = value; break;
                case "HEAD": head = value.All(c => c == '0') ? null : value; break;
                case "branch": branch = TrimHeads(value); break;
                case "bare": bare = true; break;
                case "detached": detached = true; break;
                case "prunable": prunable = true; break;
            }
        }

        Flush();
        return result;
    }

    /// <summary>解析 <c>status --porcelain=v2 --branch -z</c>。</summary>
    public static StatusResult ParseStatus(string output)
    {
        string? branch = null, head = null;
        var entries = new List<StatusEntry>();
        var tokens = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            switch (token[0])
            {
                case '#' when token.StartsWith("# branch.oid ", StringComparison.Ordinal):
                    var oid = token["# branch.oid ".Length..];
                    head = oid == "(initial)" ? null : oid;
                    break;
                case '#' when token.StartsWith("# branch.head ", StringComparison.Ordinal):
                    var name = token["# branch.head ".Length..];
                    branch = name == "(detached)" ? null : name;
                    break;
                case '1':
                    var ordinary = token.Split(' ', 9);
                    entries.Add(new StatusEntry(ordinary[8], null, KindFromXy(ordinary[1])));
                    break;
                case '2':
                    var renamed = token.Split(' ', 10);
                    entries.Add(new StatusEntry(renamed[9], tokens[++i], ChangeKind.Renamed));
                    break;
                case 'u':
                    entries.Add(new StatusEntry(token.Split(' ', 11)[10], null, ChangeKind.Conflicted));
                    break;
                case '?':
                    entries.Add(new StatusEntry(token[2..], null, ChangeKind.Untracked));
                    break;
            }
        }

        return new StatusResult(branch, head, entries);
    }

    /// <summary>解析 <c>diff --numstat -z</c>，结果以新路径为键。</summary>
    public static IReadOnlyDictionary<string, LineStat> ParseNumstat(string output)
    {
        var result = new Dictionary<string, LineStat>(StringComparer.Ordinal);
        var tokens = output.Split('\0');

        for (var i = 0; i < tokens.Length; i++)
        {
            var fields = tokens[i].Split('\t', 3);
            if (fields.Length < 3)
                continue;

            var path = fields[2];
            if (path.Length == 0)
            {
                // 重命名：随后两段依次是旧路径与新路径
                path = tokens[i + 2];
                i += 2;
            }

            var binary = fields[0] == "-";
            result[path] = new LineStat(binary ? 0 : int.Parse(fields[0]), binary ? 0 : int.Parse(fields[1]), binary);
        }

        return result;
    }

    /// <summary>解析 <c>diff --name-status -z</c>。</summary>
    public static IReadOnlyList<StatusEntry> ParseNameStatus(string output)
    {
        var result = new List<StatusEntry>();
        var tokens = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i + 1 < tokens.Length; i++)
        {
            var status = tokens[i];
            if (status[0] is 'R' or 'C')
            {
                var oldPath = tokens[++i];
                result.Add(new StatusEntry(tokens[++i], oldPath, ChangeKind.Renamed));
                continue;
            }

            var kind = status[0] switch
            {
                'A' => ChangeKind.Added,
                'D' => ChangeKind.Deleted,
                'U' => ChangeKind.Conflicted,
                _ => ChangeKind.Modified,
            };
            result.Add(new StatusEntry(tokens[++i], null, kind));
        }

        return result;
    }

    /// <summary>解析 <c>log --format=%H%x00%P%x00%ct%x00%s%x00</c>。</summary>
    public static IReadOnlyList<CommitNode> ParseCommits(string output)
    {
        var result = new List<CommitNode>();
        var tokens = output.Split('\0');

        for (var i = 0; i + 3 < tokens.Length; i += 4)
        {
            result.Add(new CommitNode(
                tokens[i].TrimStart('\r', '\n'),
                tokens[i + 1].Split(' ', StringSplitOptions.RemoveEmptyEntries),
                tokens[i + 3],
                DateTimeOffset.FromUnixTimeSeconds(long.Parse(tokens[i + 2]))));
        }

        return result;
    }

    private static ChangeKind KindFromXy(string xy) =>
        xy.Contains('A') ? ChangeKind.Added : xy.Contains('D') ? ChangeKind.Deleted : ChangeKind.Modified;

    private static (string Key, string Value) SplitFirst(string line)
    {
        var space = line.IndexOf(' ');
        return space < 0 ? (line, "") : (line[..space], line[(space + 1)..]);
    }

    private static string TrimHeads(string reference) =>
        reference.StartsWith("refs/heads/", StringComparison.Ordinal) ? reference["refs/heads/".Length..] : reference;
}
