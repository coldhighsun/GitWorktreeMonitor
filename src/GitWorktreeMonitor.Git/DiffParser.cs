using System.Text.RegularExpressions;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Git;

/// <summary>Parses the unified diff of a single file into structured hunks and lines.</summary>
public static partial class DiffParser
{
    /// <summary>Parses diff text.</summary>
    public static FileDiff Parse(string path, string diffText, bool truncated)
    {
        var hunks = new List<DiffHunk>();
        List<DiffLine>? lines = null;
        var binary = false;
        int oldNumber = 0, newNumber = 0;

        foreach (var raw in diffText.Split('\n'))
        {
            var match = HunkHeader().Match(raw);
            if (match.Success)
            {
                oldNumber = int.Parse(match.Groups[1].Value);
                newNumber = int.Parse(match.Groups[2].Value);
                lines = [];
                hunks.Add(new DiffHunk(raw.TrimEnd('\r'), lines));
                continue;
            }

            if (lines is null)
            {
                // Everything before the first hunk is the file header
                binary |= raw.StartsWith("Binary files ", StringComparison.Ordinal)
                    || raw.StartsWith("GIT binary patch", StringComparison.Ordinal);
                continue;
            }

            if (raw.Length == 0)
                continue;

            var text = raw[1..].TrimEnd('\r');
            switch (raw[0])
            {
                case ' ': lines.Add(new DiffLine(DiffLineKind.Context, oldNumber++, newNumber++, text)); break;
                case '-': lines.Add(new DiffLine(DiffLineKind.Removed, oldNumber++, null, text)); break;
                case '+': lines.Add(new DiffLine(DiffLineKind.Added, null, newNumber++, text)); break;
                case '\\': break;
                default: lines = null; break;
            }
        }

        return new FileDiff(path, binary, truncated, hunks);
    }

    [GeneratedRegex(@"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@")]
    private static partial Regex HunkHeader();
}
