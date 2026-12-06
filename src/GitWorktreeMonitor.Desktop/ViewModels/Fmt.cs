using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Desktop.Services;

namespace GitWorktreeMonitor.Desktop.ViewModels;

/// <summary>Small formatting helpers shared by the view models.</summary>
public static class Fmt
{
    /// <summary>The first seven characters of a commit id.</summary>
    public static string Short(string? sha) => sha is null ? "" : sha[..Math.Min(7, sha.Length)];

    /// <summary>The base branch a worktree is compared with: its own choice, or the one of the repository.</summary>
    public static string? BaseOf(RepositorySnapshot repo, WorktreeSnapshot? worktree) => worktree?.BaseBranch ?? repo.BaseBranch;

    /// <summary>The branch of a worktree, or a description of its detached HEAD.</summary>
    public static string Label(Localizer l, WorktreeSnapshot w) => w.Branch ?? l.T("ui.detachedWorktree", ("name", w.Name));

    /// <summary>How closely one worktree touches the others in an overlap.</summary>
    public static OverlapLevel LevelFor(Overlap overlap, string worktreeId) =>
        overlap.Levels is { } levels && levels.TryGetValue(worktreeId, out var level) ? level : overlap.Level;

    /// <summary>The other worktrees a worktree is told about in an overlap.</summary>
    public static IReadOnlyList<string> OthersIn(Overlap overlap, string worktreeId) =>
        overlap.Touching is { } touching && touching.TryGetValue(worktreeId, out var ids) && ids.Count > 0
            ? ids
            : overlap.WorktreeIds.Where(id => id != worktreeId).ToList();

    /// <summary>Overlaps whose changed lines touch; with a worktree id, only those it takes part in with its own lines.</summary>
    public static int RegionOverlaps(IEnumerable<Overlap> overlaps, string? worktreeId = null) =>
        overlaps.Count(o => (worktreeId is null ? o.Level : LevelFor(o, worktreeId)) == OverlapLevel.SameRegion);

    /// <summary>A modified text file with no added or removed lines, such as a mode-only change.</summary>
    public static bool IsContentUnchanged(FileChange file) =>
        file.Kind == ChangeKind.Modified && !file.IsBinary && file.Added == 0 && file.Removed == 0;

    /// <summary>Whether a path or branch name can be put in a command line safely: control characters cannot be quoted.</summary>
    public static bool IsQuotable(string? text) => text is not null && !text.Any(char.IsControl);

    /// <summary>Quotes a word for the shell the commands are pasted into; nothing inside the quotes is expanded.</summary>
    /// <remarks>POSIX shells get single quotes, Windows gets PowerShell's single quotes; a quote inside is doubled.</remarks>
    public static string Quote(string text, OsKind os) => os == OsKind.Windows
        ? "'" + text.Replace("'", "''").Replace("\u2018", "\u2018\u2018").Replace("\u2019", "\u2019\u2019").Replace("\u201A", "\u201A\u201A").Replace("\u201B", "\u201B\u201B") + "'"
        : "'" + text.Replace("'", "'\\''") + "'";

    /// <summary>The commands that remove a worktree for good; -d refuses to delete a branch git considers unmerged.</summary>
    /// <remarks>Empty when a name holds a control character, which cannot be quoted.</remarks>
    public static IReadOnlyList<string> CleanupCommands(RepositorySnapshot repo, WorktreeSnapshot worktree, OsKind? system = null)
    {
        var os = system ?? SystemShell.Current;
        if (!IsQuotable(repo.Path) || !IsQuotable(worktree.Path) || (worktree.Cleanup != CleanupHint.Missing && !IsQuotable(worktree.Branch)))
            return [];

        var git = $"git -C {Quote(repo.Path, os)}";
        return worktree.Cleanup == CleanupHint.Missing
            ? [$"{git} worktree prune"]
            : [$"{git} worktree remove {Quote(worktree.Path, os)}", $"{git} branch -d -- {Quote(worktree.Branch ?? "", os)}"];
    }

    /// <summary>The key of a change kind in the language dictionaries.</summary>
    public static string KindKey(ChangeKind kind) => "file.kind." + char.ToLowerInvariant(kind.ToString()[0]) + kind.ToString()[1..];

    /// <summary>The key of an activity kind in the language dictionaries.</summary>
    public static string ActivityKey(ActivityKind kind) => "activity.kind." + char.ToLowerInvariant(kind.ToString()[0]) + kind.ToString()[1..];
}
