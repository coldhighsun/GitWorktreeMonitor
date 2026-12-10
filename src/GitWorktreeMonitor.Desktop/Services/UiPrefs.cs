using System.Text.Json;
using System.Text.Json.Serialization;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>Colour theme choice.</summary>
public enum ThemeChoice
{
    /// <summary>Follow the operating system.</summary>
    System,

    /// <summary>Always light.</summary>
    Light,

    /// <summary>Always dark.</summary>
    Dark,
}

/// <summary>What the user chose in the window; the desktop counterpart of the web page's localStorage.</summary>
public sealed class UiPrefs
{
    /// <summary>Language code; null follows the system language.</summary>
    public string? Language { get; set; }

    /// <summary>Colour theme.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;

    /// <summary>The selected repository id.</summary>
    public string? Repo { get; set; }

    /// <summary>"worktrees", "graph" or "activity".</summary>
    public string View { get; set; } = "worktrees";

    /// <summary>Show diffs side by side instead of in one column.</summary>
    public bool DiffSplit { get; set; }

    /// <summary>Keep running in the tray when the window is closed.</summary>
    public bool CloseToTray { get; set; } = !OperatingSystem.IsLinux();

    /// <summary>Hide files whose content did not change.</summary>
    public bool HideUnchanged { get; set; } = true;

    /// <summary>Show changed files grouped by folder.</summary>
    public bool TreeView { get; set; }

    /// <summary>The timeline groups switched on.</summary>
    public List<string> TimelineGroups { get; set; } = ["files", "commits", "structure"];

    /// <summary>The worktree last chosen in each repository, by repository id.</summary>
    public Dictionary<string, string> Worktrees { get; set; } = [];

    /// <summary>Notify about a new commit.</summary>
    public bool NotifyNewCommit { get; set; } = true;

    /// <summary>Notify about a new overlap.</summary>
    public bool NotifyNewOverlap { get; set; } = true;

    /// <summary>Notify when a worktree went quiet.</summary>
    public bool NotifyIdle { get; set; } = true;

    /// <summary>Repositories whose notifications are off.</summary>
    public List<string> MutedRepos { get; set; } = [];

    /// <summary>
    /// Show the repository list wide, with names; otherwise it is a narrow strip of icons.
    /// </summary>
    public bool SidebarOpen { get; set; } = true;

    /// <summary>Width of the worktree list.</summary>
    public double ListWidth { get; set; } = 320;

    /// <summary>
    /// Width of the file list next to the diff.
    /// </summary>
    public double FileListWidth { get; set; } = 300;

    /// <summary>Window width.</summary>
    public double WindowWidth { get; set; } = 1360;

    /// <summary>Window height.</summary>
    public double WindowHeight { get; set; } = 840;
}

/// <summary>Keeps <see cref="UiPrefs"/> in <c>ui.json</c> of the data directory.</summary>
public sealed class UiPrefsStore(string directory)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path = Path.Combine(directory, "ui.json");

    /// <summary>Reads the preferences; a missing or damaged file gives the defaults.</summary>
    public UiPrefs Load()
    {
        try
        {
            var prefs = JsonSerializer.Deserialize<UiPrefs>(File.ReadAllText(_path), Options) ?? new UiPrefs();
            // A hand-edited file may hold null where a list or map belongs
            var defaults = new UiPrefs();
            prefs.TimelineGroups ??= defaults.TimelineGroups;
            prefs.Worktrees ??= defaults.Worktrees;
            prefs.MutedRepos ??= defaults.MutedRepos;
            return prefs;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new UiPrefs();
        }
    }

    /// <summary>Writes the preferences atomically; failing to save is not worth bothering the user.</summary>
    public void Save(UiPrefs prefs)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(prefs, Options));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
