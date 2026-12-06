using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>A folder of changed files.</summary>
public sealed class TreeNode(string name, string path)
{
    /// <summary>Display name; several folder names joined with "/" when a chain was merged.</summary>
    public string Name { get; set; } = name;

    /// <summary>Full path of the folder.</summary>
    public string Path { get; set; } = path;

    /// <summary>Path of the first folder of a merged chain; stays put when the chain is split.</summary>
    public string? Key { get; set; }

    /// <summary>Sub-folders by their own name.</summary>
    public Dictionary<string, TreeNode> Dirs { get; set; } = [];

    /// <summary>Files directly in the folder.</summary>
    public List<FileChange> Files { get; } = [];

    /// <summary>Number of files in the folder and below.</summary>
    public int Count => Files.Count + Dirs.Values.Sum(d => d.Count);
}

/// <summary>Groups changed files by folder.</summary>
public static class FileTree
{
    /// <summary>Builds the tree; a folder holding only one sub-folder and no files is merged into it (a/b/c on one row).</summary>
    public static TreeNode Build(IEnumerable<FileChange> files)
    {
        var root = new TreeNode("", "");
        foreach (var file in files)
        {
            var parts = file.Path.Split('/');
            var node = root;
            foreach (var part in parts[..^1])
            {
                if (!node.Dirs.TryGetValue(part, out var child))
                    node.Dirs[part] = child = new TreeNode(part, node.Path.Length > 0 ? $"{node.Path}/{part}" : part);
                node = child;
            }

            node.Files.Add(file);
        }

        Compress(root);
        return root;
    }

    private static void Compress(TreeNode node)
    {
        foreach (var (key, child) in node.Dirs.ToList())
        {
            var merged = child;
            while (merged.Files.Count == 0 && merged.Dirs.Count == 1)
            {
                var only = merged.Dirs.Values.First();
                only.Key = merged.Key ?? merged.Path;
                only.Name = $"{merged.Name}/{only.Name}";
                merged = only;
            }

            Compress(merged);
            node.Dirs.Remove(key);
            node.Dirs[merged.Name] = merged;
        }
    }
}
