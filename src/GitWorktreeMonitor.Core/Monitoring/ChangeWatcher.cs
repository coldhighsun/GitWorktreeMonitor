namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Watches a directory recursively, filtering out noise from build output and the git object store.</summary>
public sealed class ChangeWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;

    /// <summary>Starts watching.</summary>
    /// <param name="directory">Directory to watch.</param>
    /// <param name="onChanged">Receives changed paths.</param>
    /// <param name="onError">Called on buffer overflow or when the directory becomes invalid.</param>
    public ChangeWatcher(string directory, Action<string> onChanged, Action onError)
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
            if (!IsIgnored(isGitDirectory ? ".git/" + relative : relative))
                onChanged(e.FullPath);
        }

        _watcher.Changed += Handle;
        _watcher.Created += Handle;
        _watcher.Deleted += Handle;
        _watcher.Renamed += (sender, e) => Handle(sender, e);
        _watcher.Error += (_, _) => onError();
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Whether a relative path is noise that can be ignored.</summary>
    public static bool IsIgnored(string relativePath)
    {
        var segments = relativePath.Split('/', '\\');
        for (var i = 0; i < segments.Length; i++)
        {
            if (segments[i] is "node_modules" or "bin" or "obj")
                return true;
            if (segments[i] == ".git" && i + 1 < segments.Length && segments[i + 1] == "objects")
                return true;
        }

        return false;
    }

    /// <inheritdoc />
    public void Dispose() => _watcher.Dispose();
}
