namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>递归监听一个目录，过滤掉构建产物和 git 对象库的噪声。</summary>
public sealed class ChangeWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;

    /// <summary>开始监听。</summary>
    /// <param name="directory">被监听目录。</param>
    /// <param name="onChanged">收到变化路径。</param>
    /// <param name="onError">缓冲区溢出或目录失效。</param>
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

    /// <summary>相对路径是否属于可忽略的噪声。</summary>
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
