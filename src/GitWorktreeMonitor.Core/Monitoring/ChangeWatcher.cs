using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Watches a directory recursively, filtering out noise from build output and the git object store.</summary>
public sealed class ChangeWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;

    /// <summary>Starts watching.</summary>
    /// <param name="directory">Directory to watch.</param>
    /// <param name="onChanged">Receives changed paths.</param>
    /// <param name="onError">Called on buffer overflow or when the directory becomes invalid.</param>
    /// <param name="ignoredDirectories">
    /// Gives the directory names to ignore; asked for on every event, so a changed setting applies without restarting the watcher.
    /// Defaults to <see cref="MonitorSettings.DefaultIgnoredDirectories"/>.
    /// </param>
    public ChangeWatcher(
        string directory, Action<string> onChanged, Action onError,
        Func<IReadOnlyList<string>>? ignoredDirectories = null)
    {
        var isGitDirectory = Path.GetFileName(directory) == ".git";
        _watcher = new FileSystemWatcher(directory)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                | NotifyFilters.Size | NotifyFilters.CreationTime,
        };

        void Handle(object sender, FileSystemEventArgs e)
        {
            var relative = Path.GetRelativePath(directory, e.FullPath);
            var ignored = ignoredDirectories?.Invoke() ?? MonitorSettings.DefaultIgnoredDirectories;
            if (!IsIgnored(isGitDirectory ? ".git/" + relative : relative, ignored))
                onChanged(e.FullPath);
        }

        _watcher.Changed += Handle;
        _watcher.Created += Handle;
        _watcher.Deleted += Handle;
        _watcher.Renamed += (sender, e) => Handle(sender, e);
        _watcher.Error += (_, _) => onError();
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Whether a relative path is noise that can be ignored, using the default directory names.</summary>
    public static bool IsIgnored(string relativePath) => IsIgnored(relativePath, MonitorSettings.DefaultIgnoredDirectories);

    /// <summary>
    /// Whether a relative path is noise that can be ignored: it passes through one of the given directories,
    /// or through the object store of git.
    /// </summary>
    /// <param name="relativePath">Path relative to the watched directory, with either kind of separator.</param>
    /// <param name="ignoredDirectories">Directory names to ignore, compared without regard to case.</param>
    /// <returns>True when events for this path are not interesting.</returns>
    public static bool IsIgnored(string relativePath, IReadOnlyList<string> ignoredDirectories)
    {
        var segments = relativePath.Split('/', '\\');
        for (var i = 0; i < segments.Length; i++)
        {
            if (ignoredDirectories.Contains(segments[i], StringComparer.OrdinalIgnoreCase))
                return true;
            if (segments[i] == ".git" && i + 1 < segments.Length && segments[i + 1] == "objects")
                return true;
        }

        return false;
    }

    /// <inheritdoc />
    public void Dispose() => _watcher.Dispose();
}
