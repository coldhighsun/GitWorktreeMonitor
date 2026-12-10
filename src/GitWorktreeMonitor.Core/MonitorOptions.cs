namespace GitWorktreeMonitor.Core;

/// <summary>Runtime options of the monitor.</summary>
public sealed class MonitorOptions
{
    /// <summary>Directory holding configuration and timelines.</summary>
    public string DataDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitWorktreeMonitor");

    /// <summary>Fallback polling interval.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Quiet period used to debounce file events.</summary>
    public TimeSpan Quiet { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Longest delay before a refresh while writes keep coming.</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How long after the last change a worktree counts as active.</summary>
    public TimeSpan ActiveWindow { get; set; } = TimeSpan.FromMinutes(2);
}
