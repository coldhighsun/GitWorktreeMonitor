using System.Globalization;

namespace GitWorktreeMonitor.Contracts;

/// <summary>A user-facing text the client translates: a message code plus its values.</summary>
/// <param name="Code">Message code, one of <see cref="TextCodes"/>.</param>
/// <param name="Args">Named values inserted into the message.</param>
/// <param name="Items">A list the client joins with the separator of its language.</param>
/// <param name="Cause">The underlying reason, translated on its own.</param>
public sealed record UiText(
    string Code, IReadOnlyDictionary<string, string>? Args = null, IReadOnlyList<string>? Items = null, UiText? Cause = null)
{
    /// <summary>Text shown as is, such as git or operating system output.</summary>
    public static UiText Raw(string text) => Of(TextCodes.Raw, ("text", text));

    /// <summary>Builds a text from named values, formatted with the invariant culture.</summary>
    public static UiText Of(string code, params (string Name, object Value)[] args) =>
        new(code, args.Length == 0
            ? null
            : args.ToDictionary(a => a.Name, a => Convert.ToString(a.Value, CultureInfo.InvariantCulture) ?? ""));

    /// <summary>Compact form for logs and exception messages.</summary>
    public override string ToString()
    {
        var text = Code;
        if (Args is not null)
            text += " " + string.Join(", ", Args.Select(a => $"{a.Key}={a.Value}"));
        if (Items is not null)
            text += $" [{string.Join(", ", Items)}]";
        return Cause is null ? text : $"{text}: {Cause}";
    }
}

/// <summary>Message codes; every code except <see cref="Raw"/> needs a translation in the client.</summary>
public static class TextCodes
{
    /// <summary>Untranslated text.</summary>
    public const string Raw = "raw";

    /// <summary>A git command timed out.</summary>
    public const string GitTimeout = "git.timeout";

    /// <summary>git failed without an error message.</summary>
    public const string GitExit = "git.exit";

    /// <summary>git could not be started.</summary>
    public const string GitStartFailed = "git.startFailed";

    /// <summary>A monitored repository can no longer be located.</summary>
    public const string RepoUnavailable = "repo.unavailable";

    /// <summary>The directory to add does not exist.</summary>
    public const string RepoDirectoryMissing = "repo.directoryMissing";

    /// <summary>Reading a repository failed.</summary>
    public const string RepoReadFailed = "repo.readFailed";

    /// <summary>The directory is not a repository that can be monitored.</summary>
    public const string RepoNotMonitorable = "repo.notMonitorable";

    /// <summary>The requested base branch does not exist.</summary>
    public const string RepoBranchNotFound = "repo.branchNotFound";

    /// <summary>No repository path was given.</summary>
    public const string RepoPathRequired = "repo.pathRequired";

    /// <summary>The quiet time is out of range.</summary>
    public const string SettingsIdleRange = "settings.idleRange";

    /// <summary>The polling interval is out of range.</summary>
    public const string SettingsPollRange = "settings.pollRange";

    /// <summary>The active window is out of range.</summary>
    public const string SettingsActiveRange = "settings.activeRange";

    /// <summary>An ignored directory name is not a plain directory name.</summary>
    public const string SettingsIgnoredInvalid = "settings.ignoredInvalid";

    /// <summary>Too many ignored directories.</summary>
    public const string SettingsIgnoredTooMany = "settings.ignoredTooMany";

    /// <summary>Reading a diff failed.</summary>
    public const string DiffReadFailed = "diff.readFailed";

    /// <summary>The diff scope is unknown.</summary>
    public const string DiffInvalidScope = "diff.invalidScope";

    /// <summary>Many files changed at once.</summary>
    public const string ActivityBulk = "activity.bulk";

    /// <summary>A branch switch involving a detached HEAD.</summary>
    public const string ActivityBranchSwitched = "activity.branchSwitched";

    /// <summary>A worktree with a detached HEAD.</summary>
    public const string ActivityDetached = "activity.detached";

    /// <summary>A new commit.</summary>
    public const string AlertCommit = "alert.commit";

    /// <summary>A file is changed by several worktrees.</summary>
    public const string AlertOverlap = "alert.overlap";

    /// <summary>Several worktrees changed the same lines of a file.</summary>
    public const string AlertRegionOverlap = "alert.regionOverlap";

    /// <summary>Many files started overlapping at once.</summary>
    public const string AlertOverlaps = "alert.overlaps";

    /// <summary>A worktree went quiet.</summary>
    public const string AlertIdle = "alert.idle";
}
