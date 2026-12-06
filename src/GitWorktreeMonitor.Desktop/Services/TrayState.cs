namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>What the tray icon shows: a red dot while changed lines of several worktrees touch.</summary>
/// <param name="Repositories">Number of monitored repositories.</param>
/// <param name="Overlaps">Number of files several worktrees change.</param>
/// <param name="Alert">Whether lines overlap, so a merge will probably conflict.</param>
public readonly record struct TrayState(int Repositories, int Overlaps, bool Alert)
{
    /// <summary>The tooltip of the icon.</summary>
    public string Tooltip(Localizer l) =>
        "Git Worktree Monitor\n" + l.T("desktop.tray.tip", ("repos", Repositories), ("overlaps", Overlaps));
}
