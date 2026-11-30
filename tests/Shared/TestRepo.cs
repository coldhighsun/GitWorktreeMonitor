using System.Diagnostics;
using System.Text;

namespace GitWorktreeMonitor.Testing;

/// <summary>A real git repository in a temp directory; linked worktrees are created under the same temp parent.</summary>
public sealed class TestRepo : IDisposable
{
    private readonly string _container;

    private TestRepo(string container)
    {
        _container = container;
        Root = Path.Combine(container, "repo");
    }

    public string Root { get; }

    /// <summary>The temp parent directory, usable for non-repository folders.</summary>
    public string Container => _container;

    public static async Task<TestRepo> CreateAsync(bool initialCommit = true)
    {
        var container = Path.Combine(ResolveRealPath(Path.GetTempPath()), "gwm-tests", Guid.NewGuid().ToString("N"));
        var repo = new TestRepo(container);
        Directory.CreateDirectory(repo.Root);
        await repo.GitAsync(repo.Root, "init", "-b", "main");
        await repo.GitAsync(repo.Root, "config", "user.name", "Test");
        await repo.GitAsync(repo.Root, "config", "user.email", "test@example.invalid");
        await repo.GitAsync(repo.Root, "config", "core.autocrlf", "false");
        await repo.GitAsync(repo.Root, "config", "commit.gpgsign", "false");
        if (initialCommit)
        {
            repo.Write("readme.txt", "hello\n");
            await repo.CommitAllAsync("initial");
        }

        return repo;
    }

    /// <summary>
    /// Resolves symbolic links in every segment of an existing directory path. On macOS the temp
    /// directory lives under <c>/var</c>, a link to <c>/private/var</c>, and git reports the resolved path.
    /// </summary>
    /// <param name="path">An existing directory path.</param>
    /// <returns>The path with all directory links resolved.</returns>
    private static string ResolveRealPath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (var segment in full[root.Length..].Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            var target = new DirectoryInfo(current).ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null)
            {
                current = target.FullName;
            }
        }

        return current;
    }

    public string Write(string relativePath, string text, string? root = null)
    {
        var full = Path.Combine(root ?? Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text, new UTF8Encoding(false));
        return full;
    }

    public async Task CommitAllAsync(string message, string? root = null)
    {
        await GitAsync(root ?? Root, "add", "-A");
        await GitAsync(root ?? Root, "commit", "--allow-empty", "-m", message);
    }

    public async Task<string> AddWorktreeAsync(string name, string branch)
    {
        var path = Path.Combine(_container, name);
        await GitAsync(Root, "worktree", "add", "-b", branch, path);
        return path;
    }

    public async Task GitAsync(string cwd, params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = cwd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        await stdout;
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"git {string.Join(' ', args)} failed: {await stderr}");
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_container, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(_container, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
