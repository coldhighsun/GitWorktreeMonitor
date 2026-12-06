namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>Turns what was dropped on the window into folders that may hold a repository.</summary>
public static class DropPaths
{
    /// <summary>A folder stands for itself, a file for the folder it is in; anything else is ignored and duplicates are dropped.</summary>
    /// <param name="paths">The local paths of the dropped items.</param>
    public static IReadOnlyList<string> Folders(IEnumerable<string?> paths)
    {
        var result = new List<string>();
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;

            var folder = Directory.Exists(path) ? path : File.Exists(path) ? Path.GetDirectoryName(path) : null;
            if (folder is not null && !result.Contains(folder, StringComparer.Ordinal))
                result.Add(folder);
        }

        return result;
    }
}
