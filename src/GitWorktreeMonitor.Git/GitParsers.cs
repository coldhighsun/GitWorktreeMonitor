using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Git;

/// <summary>One item of <c>git worktree list</c>.</summary>
public sealed record WorktreeEntry(
    string Path, string? HeadSha, string? Branch, bool IsBare, bool IsDetached, bool IsPrunable, bool IsLocked = false);

/// <summary>Status of one file.</summary>
public sealed record StatusEntry(string Path, string? OldPath, ChangeKind Kind);

/// <summary>Parsed result of <c>git status</c>.</summary>
public sealed record StatusResult(string? Branch, string? HeadSha, IReadOnlyList<StatusEntry> Entries, RemoteSync? Remote = null);

/// <summary>Added and removed line counts of one file.</summary>
public sealed record LineStat(int Added, int Removed, bool IsBinary);

/// <summary>
/// A run of lines of the old file, inclusive at both ends. An insertion is an empty run: it starts on the line
/// after the insertion point and ends on the line before it, so <c>End == Start - 1</c>.
/// </summary>
/// <param name="Start">First affected line.</param>
/// <param name="End">Last affected line.</param>
public sealed record LineRange(int Start, int End)
{
    /// <summary>The whole file, for a file that has no old version to compare with.</summary>
    public static LineRange Everything { get; } = new(1, int.MaxValue);

    /// <summary>Whether the runs share a line or lie directly next to each other, which git also cannot merge on its own.</summary>
    public bool Touches(LineRange other) =>
        (long)Start <= (long)other.End + 1 && (long)other.Start <= (long)End + 1;
}

/// <summary>A commit in the commit graph.</summary>
public sealed record CommitNode(string Sha, IReadOnlyList<string> Parents, string Subject, DateTimeOffset Time);

/// <summary>Parsers for git's machine-readable (<c>-z</c>) output.</summary>
public static partial class GitParsers
{
    /// <summary>Parses <c>worktree list --porcelain -z</c>.</summary>
    public static IReadOnlyList<WorktreeEntry> ParseWorktreeList(string output)
    {
        var result = new List<WorktreeEntry>();
        string? path = null, head = null, branch = null;
        bool bare = false, detached = false, prunable = false, locked = false;

        void Flush()
        {
            if (path is not null)
                result.Add(new WorktreeEntry(path, head, branch, bare, detached, prunable, locked));
            path = head = branch = null;
            bare = detached = prunable = locked = false;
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
                // "locked" alone, or followed by the reason
                case "locked": locked = true; break;
            }
        }

        Flush();
        return result;
    }

    /// <summary>Parses <c>status --porcelain=v2 --branch -z</c>.</summary>
    public static StatusResult ParseStatus(string output)
    {
        string? branch = null, head = null, upstream = null;
        (int Ahead, int Behind)? counts = null;
        var entries = new List<StatusEntry>();
        var tokens = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            switch (token[0])
            {
                case '#' when token.StartsWith("# branch.upstream ", StringComparison.Ordinal):
                    upstream = token["# branch.upstream ".Length..];
                    break;
                case '#' when token.StartsWith("# branch.ab ", StringComparison.Ordinal):
                    counts = ParseAheadBehind(token["# branch.ab ".Length..]);
                    break;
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

        // A path can be reported twice, e.g. deleted in the index but recreated in the work tree (tracked + untracked); keep the tracked entry
        var unique = entries
            .GroupBy(e => e.Path, StringComparer.Ordinal)
            .Select(g => g.FirstOrDefault(e => e.Kind != ChangeKind.Untracked) ?? g.First())
            .ToList();

        // git leaves out branch.ab when the upstream no longer exists, so there is nothing to compare then
        var remote = upstream is not null && counts is { } c ? new RemoteSync(upstream, c.Ahead, c.Behind) : null;
        return new StatusResult(branch, head, unique, remote);
    }

    /// <summary>
    /// Parses the tracking state shown by <c>for-each-ref</c> with <c>%(upstream:track,nobracket)</c>,
    /// such as <c>ahead 1, behind 2</c>; an empty text means in sync and <c>gone</c> means the upstream was deleted.
    /// </summary>
    /// <param name="upstream">Upstream name; empty when the branch has none.</param>
    /// <param name="track">Tracking text.</param>
    /// <returns>The comparison, or null when there is no usable upstream.</returns>
    public static RemoteSync? ParseTrack(string upstream, string track)
    {
        if (upstream.Length == 0 || track == "gone")
        {
            return null;
        }

        var ahead = 0;
        var behind = 0;
        foreach (var part in track.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = part.Split(' ', 2);
            if (fields.Length == 2 && int.TryParse(fields[1], out var count))
            {
                if (fields[0] == "ahead")
                {
                    ahead = count;
                }
                else if (fields[0] == "behind")
                {
                    behind = count;
                }
            }
        }

        return new RemoteSync(upstream, ahead, behind);
    }

    // Parses "+A -B" from "# branch.ab +A -B"
    private static (int Ahead, int Behind)? ParseAheadBehind(string text)
    {
        var parts = text.Split(' ');
        return parts.Length == 2
            && int.TryParse(parts[0].TrimStart('+'), out var ahead)
            && int.TryParse(parts[1].TrimStart('-'), out var behind)
                ? (ahead, behind)
                : null;
    }

    /// <summary>Parses <c>diff --numstat -z</c>, keyed by the new path.</summary>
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
                // Rename: the next two tokens are the old path and the new path
                path = tokens[i + 2];
                i += 2;
            }

            var binary = fields[0] == "-";
            result[path] = new LineStat(binary ? 0 : int.Parse(fields[0]), binary ? 0 : int.Parse(fields[1]), binary);
        }

        return result;
    }

    /// <summary>
    /// Reads the changed runs of the old file from the <c>@@ -a,b +c,d @@</c> headers of a diff made with <c>-U0</c>.
    /// </summary>
    /// <param name="output">Diff text of a single file.</param>
    /// <returns>The runs in file order; empty when there is no hunk.</returns>
    public static IReadOnlyList<LineRange> ParseOldRanges(string output)
    {
        var result = new List<LineRange>();
        foreach (var line in output.Split('\n'))
        {
            var match = OldRangeHeader().Match(line);
            if (!match.Success)
            {
                continue;
            }

            var start = int.Parse(match.Groups[1].Value);
            var count = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 1;
            // "-n,0" means lines were inserted after line n
            result.Add(count == 0 ? new LineRange(start + 1, start) : new LineRange(start, start + count - 1));
        }

        return result;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^@@ -(\d+)(?:,(\d+))? \+")]
    private static partial System.Text.RegularExpressions.Regex OldRangeHeader();

    /// <summary>Parses <c>diff --name-status -z</c>.</summary>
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

    /// <summary>Parses <c>log --format=%H%x00%P%x00%ct%x00%s%x00</c>.</summary>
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
