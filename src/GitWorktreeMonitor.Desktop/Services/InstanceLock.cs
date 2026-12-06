namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>Keeps a second copy of the program from using the same data directory.</summary>
public sealed class InstanceLock : IDisposable
{
    private readonly FileStream? _file;

    private InstanceLock(FileStream? file) => _file = file;

    /// <summary>Takes the lock of a data directory; null when another copy of the program holds it.</summary>
    public static InstanceLock? TryAcquire(string directory)
    {
        Directory.CreateDirectory(directory);
        try
        {
            return new InstanceLock(new FileStream(Path.Combine(directory, "app.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            // A directory that cannot be written cannot be locked either; the monitor reports that problem itself,
            // and not starting at all would only hide it
            return new InstanceLock(null);
        }
    }

    /// <summary>Gives the lock back.</summary>
    public void Dispose() => _file?.Dispose();
}
