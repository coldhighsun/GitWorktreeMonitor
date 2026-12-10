using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Desktop.Services;

namespace GitWorktreeMonitor.Desktop.ViewModels;

/// <summary>A point in time shown as "3 minutes ago"; <see cref="Refresh"/> brings the text up to date.</summary>
public sealed partial class TimeAgo(DateTimeOffset? time) : ObservableObject
{
    [ObservableProperty]
    private string _text = Format(time, DateTimeOffset.Now);

    /// <summary>Recomputes the text.</summary>
    public void Refresh() => Text = Format(time, DateTimeOffset.Now);

    /// <summary>The relative description of a moment.</summary>
    public static string Format(DateTimeOffset? time, DateTimeOffset now)
    {
        var l = Localizer.Instance;
        if (time is null)
            return l.T("ui.never");

        var seconds = (long)(now - time.Value).TotalSeconds;
        return seconds switch
        {
            < 5 => l.T("ui.justNow"),
            < 60 => l.T("ui.secondsAgo", ("count", seconds)),
            < 3600 => l.T("ui.minutesAgo", ("count", seconds / 60)),
            < 86400 => l.T("ui.hoursAgo", ("count", seconds / 3600)),
            _ => time.Value.ToLocalTime().ToString("d", l.Culture),
        };
    }
}

/// <summary>An entry of the repository list.</summary>
public sealed class RepoItem
{
    /// <summary>Repository id.</summary>
    public required string Id { get; init; }

    /// <summary>Name.</summary>
    public required string Name { get; init; }

    /// <summary>Path, as tooltip.</summary>
    public required string Path { get; init; }

    /// <summary>
    /// The first letter of the name in upper case, shown when the sidebar is narrow.
    /// </summary>
    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : System.Globalization.StringInfo.GetNextTextElement(Name.Trim()).ToUpperInvariant();

    /// <summary>
    /// Name and path, as tooltip.
    /// </summary>
    public string NameAndPath => $"{Name}\n{Path}";

    /// <summary>
    /// Whether the overlap or the error badge exists, which the narrow sidebar shows as a dot.
    /// </summary>
    public bool HasAlert => OverlapText is not null || ErrorText is not null;

    /// <summary>
    /// Whether the narrow sidebar paints the dot red.
    /// </summary>
    public bool AlertBad => OverlapBad || ErrorText is not null;

    /// <summary>Whether a worktree changed recently.</summary>
    public bool IsActive { get; init; }

    /// <summary>Whether this is the selected repository.</summary>
    public bool IsSelected { get; init; }

    /// <summary>Overlap badge such as "⚠ 2"; null without overlaps.</summary>
    public string? OverlapText { get; init; }

    /// <summary>Whether lines overlap, which paints the badge red.</summary>
    public bool OverlapBad { get; init; }

    /// <summary>Tooltip of the overlap badge.</summary>
    public string? OverlapTip { get; init; }

    /// <summary>Error badge text; null without error.</summary>
    public string? ErrorText { get; init; }

    /// <summary>Error description.</summary>
    public string? ErrorTip { get; init; }

    /// <summary>Selects the repository.</summary>
    public required ICommand Select { get; init; }
}

/// <summary>A row of the worktree list.</summary>
public sealed class WorktreeRowVM
{
    /// <summary>Worktree id.</summary>
    public required string Id { get; init; }

    /// <summary>Path, as tooltip and in the detail header.</summary>
    public required string Path { get; init; }

    /// <summary>Branch or detached label.</summary>
    public required string Label { get; init; }

    /// <summary>Name and short commit id.</summary>
    public required string SubTitle { get; init; }

    /// <summary>Whether it changed recently.</summary>
    public bool IsActive { get; init; }

    /// <summary>The main worktree.</summary>
    public bool IsMain { get; init; }

    /// <summary>"Main" badge text, or null.</summary>
    public string? MainBadge { get; init; }

    /// <summary>Whether it is the selected worktree.</summary>
    public bool IsSelected { get; init; }

    /// <summary>The worktree is missing or broken.</summary>
    public bool IsBroken { get; init; }

    /// <summary>Number of changed files, 0 when none.</summary>
    public int FileCount { get; init; }

    /// <summary>Added lines such as "+12"; null without changes.</summary>
    public string? Added { get; init; }

    /// <summary>Removed lines such as "−3"; null without changes.</summary>
    public string? Removed { get; init; }

    /// <summary>Commits ahead of the base, such as "↑2".</summary>
    public string? Ahead { get; init; }

    /// <summary>Commits behind the base, such as "↓1".</summary>
    public string? Behind { get; init; }

    /// <summary>Tooltip of the ahead and behind counts.</summary>
    public string? AheadTip { get; init; }

    /// <summary>Overlap tag such as "⚠ 2"; null without overlaps.</summary>
    public string? OverlapText { get; init; }

    /// <summary>Whether lines overlap, which paints the tag red.</summary>
    public bool OverlapBad { get; init; }

    /// <summary>Tooltip of the overlap tag.</summary>
    public string? OverlapTip { get; init; }

    /// <summary>Own base branch badge, or null.</summary>
    public string? OwnBase { get; init; }

    /// <summary>The own base branch is gone.</summary>
    public bool OwnBaseBad { get; init; }

    /// <summary>Tooltip of the own base badge.</summary>
    public string? OwnBaseTip { get; init; }

    /// <summary>Removal hint, or null.</summary>
    public string? Cleanup { get; init; }

    /// <summary>Tooltip of the removal hint.</summary>
    public string? CleanupTip { get; init; }

    /// <summary>Remote state such as "origin/x ↑1 ↓2"; null when unknown.</summary>
    public string? Remote { get; init; }

    /// <summary>The remote is ahead of this worktree.</summary>
    public bool RemoteWarn { get; init; }

    /// <summary>Tooltip of the remote state.</summary>
    public string? RemoteTip { get; init; }

    /// <summary>Error lines, shown red.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Whether there are errors.</summary>
    public bool HasErrors => Errors.Count > 0;

    /// <summary>The time of the last activity.</summary>
    public TimeAgo? Time { get; init; }

    /// <summary>Selects the worktree.</summary>
    public required ICommand Select { get; init; }
}

/// <summary>An entry of the overlap bar: a file several worktrees change.</summary>
public sealed class AttentionVM
{
    /// <summary>Relative path.</summary>
    public required string Path { get; init; }

    /// <summary>The worktrees that change it.</summary>
    public required string Names { get; init; }

    /// <summary>Description of how close the changes are.</summary>
    public required string LevelText { get; init; }

    /// <summary>The overlap level.</summary>
    public required OverlapLevel Level { get; init; }

    /// <summary>Changed lines touch.</summary>
    public bool IsRegion => Level == OverlapLevel.SameRegion;

    /// <summary>Only the file is shared.</summary>
    public bool IsFile => Level == OverlapLevel.SameFile;

    /// <summary>Not compared line by line.</summary>
    public bool IsUnknown => Level == OverlapLevel.Unknown;

    /// <summary>Jumps to the file.</summary>
    public required ICommand Open { get; init; }
}

/// <summary>One side of a row of a side-by-side diff.</summary>
/// <param name="Number">Line number; empty for a gap.</param>
/// <param name="Text">Content.</param>
/// <param name="Kind">"added", "removed", "context" or "empty".</param>
public sealed record SplitCell(string Number, string Text, string Kind)
{
    /// <summary>Added line.</summary>
    public bool IsAdded => Kind == "added";

    /// <summary>Removed line.</summary>
    public bool IsRemoved => Kind == "removed";

    /// <summary>No line on this side.</summary>
    public bool IsEmpty => Kind == "empty";
}

/// <summary>A row of a side-by-side diff: a hunk header or two cells.</summary>
/// <param name="Hunk">The header text of a hunk; null for a line row.</param>
/// <param name="Left">The old side.</param>
/// <param name="Right">The new side.</param>
public sealed record SplitRowVM(string? Hunk, SplitCell Left, SplitCell Right)
{
    /// <summary>A hunk header row.</summary>
    public bool IsHunk => Hunk is not null;

    /// <summary>A line row.</summary>
    public bool IsLine => Hunk is null;
}

/// <summary>Builds the rows of a side-by-side diff from unified rows.</summary>
public static class SplitDiff
{
    private static readonly SplitCell Gap = new("", "", "empty");

    /// <summary>Pairs removed and added blocks line by line; context lines appear on both sides.</summary>
    public static List<SplitRowVM> Build(IReadOnlyList<DiffRowVM> rows)
    {
        var result = new List<SplitRowVM>();
        var removed = new List<DiffRowVM>();
        var added = new List<DiffRowVM>();

        void Flush()
        {
            for (var i = 0; i < Math.Max(removed.Count, added.Count); i++)
            {
                var left = i < removed.Count ? new SplitCell(removed[i].Old, removed[i].Text, "removed") : Gap;
                var right = i < added.Count ? new SplitCell(added[i].New, added[i].Text, "added") : Gap;
                result.Add(new SplitRowVM(null, left, right));
            }

            removed.Clear();
            added.Clear();
        }

        foreach (var row in rows)
        {
            if (row.IsRemoved)
            {
                // An added line seen before this one belongs to an earlier block
                if (added.Count > 0)
                    Flush();
                removed.Add(row);
            }
            else if (row.IsAdded)
            {
                added.Add(row);
            }
            else
            {
                Flush();
                result.Add(row.IsHunk
                    ? new SplitRowVM(row.Text, Gap, Gap)
                    : new SplitRowVM(null, new SplitCell(row.Old, row.Text, "context"), new SplitCell(row.New, row.Text, "context")));
            }
        }

        Flush();
        return result;
    }
}

/// <summary>A row of the file list: a folder or a changed file.</summary>
public sealed class FileRowVM
{
    /// <summary>A folder row.</summary>
    public bool IsDir { get; init; }

    /// <summary>Left margin in pixels.</summary>
    public double Indent { get; init; }

    /// <summary>Left margin as a thickness.</summary>
    public Avalonia.Thickness IndentMargin => new(Indent, 0, 0, 0);

    /// <summary>Folder caret.</summary>
    public string Caret { get; init; } = "";

    /// <summary>Folder or file name.</summary>
    public required string Name { get; init; }

    /// <summary>Full path, as tooltip.</summary>
    public required string Path { get; init; }

    /// <summary>Number of files in a folder.</summary>
    public string Count { get; init; } = "";

    /// <summary>Letter of the change kind.</summary>
    public string Kind { get; init; } = "";

    /// <summary>Class name of the kind colour.</summary>
    public string KindClass { get; init; } = "";

    /// <summary>Added lines.</summary>
    public string? Plus { get; init; }

    /// <summary>Removed lines.</summary>
    public string? Minus { get; init; }

    /// <summary>Text instead of counts for binary files.</summary>
    public string? BinaryText { get; init; }

    /// <summary>Overlap description, or null.</summary>
    public string? Overlap { get; init; }

    /// <summary>The overlap is on the same lines.</summary>
    public bool OverlapWarn { get; init; }

    /// <summary>Whether this file is selected.</summary>
    public bool IsSelected { get; init; }

    /// <summary>A collapsed folder that hides the selected file.</summary>
    public bool HoldsSelection { get; init; }

    /// <summary>Opens the file or toggles the folder.</summary>
    public required ICommand Activate { get; init; }
}

/// <summary>A row of a diff.</summary>
/// <param name="Kind">"hunk", "context", "added" or "removed".</param>
/// <param name="Old">Old line number.</param>
/// <param name="New">New line number.</param>
/// <param name="Mark">"+", "-" or " ".</param>
/// <param name="Text">Content.</param>
public sealed record DiffRowVM(string Kind, string Old, string New, string Mark, string Text)
{
    /// <summary>Hunk header row.</summary>
    public bool IsHunk => Kind == "hunk";

    /// <summary>Added line.</summary>
    public bool IsAdded => Kind == "added";

    /// <summary>Removed line.</summary>
    public bool IsRemoved => Kind == "removed";
}

/// <summary>A row of the timeline column.</summary>
public sealed class TimelineRowVM
{
    /// <summary>A day heading.</summary>
    public bool IsDay { get; init; }

    /// <summary>A "load earlier" button.</summary>
    public bool IsMore { get; init; }

    /// <summary>A plain message such as "no entries match".</summary>
    public bool IsMessage { get; init; }

    /// <summary>An entry.</summary>
    public bool IsEntry => !IsDay && !IsMore && !IsMessage;

    /// <summary>Heading, button or message text.</summary>
    public string Text { get; init; } = "";

    /// <summary>Time of an entry.</summary>
    public string Time { get; init; } = "";

    /// <summary>Full time as tooltip.</summary>
    public string TimeTip { get; init; } = "";

    /// <summary>Worktree label.</summary>
    public string Worktree { get; init; } = "";

    /// <summary>Kind label.</summary>
    public string Kind { get; init; } = "";

    /// <summary>Kind colour class: "add", "remove", "commit" or "".</summary>
    public string KindClass { get; init; } = "";

    /// <summary>Related file.</summary>
    public string Path { get; init; } = "";

    /// <summary>Description.</summary>
    public string Detail { get; init; } = "";

    /// <summary>Whether there is a description.</summary>
    public bool HasDetail => Detail.Length > 0;

    /// <summary>Opens the entry, or loads more.</summary>
    public ICommand? Activate { get; init; }
}

/// <summary>An item of a choice list.</summary>
/// <param name="Id">Value.</param>
/// <param name="Label">Text.</param>
public sealed record OptionItem(string Id, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}
