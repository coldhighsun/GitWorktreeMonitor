using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Git;

/// <summary>Result of a git command.</summary>
public sealed record GitResult(int ExitCode, string StdOut, string StdErr, bool Truncated);

/// <summary>git could not be run or failed.</summary>
public sealed class GitException(UiText text) : Exception(text.ToString())
{
    /// <summary>Error description for the client to translate.</summary>
    public UiText Text { get; } = text;

    /// <summary>The text to show for a failed read; other exceptions keep their own message.</summary>
    public static UiText TextOf(Exception e) => e is GitException git ? git.Text : UiText.Raw(e.Message);
}

/// <summary>Runs git read-only: no optional locks and no fsmonitor hook.</summary>
public sealed class GitRunner(TimeSpan? timeout = null, int maxConcurrency = 4)
{
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(20);
    private readonly SemaphoreSlim _slots = new(maxConcurrency, maxConcurrency);
    private long _invocations;

    /// <summary>Number of git commands started so far, for observing overhead.</summary>
    public long Invocations => Interlocked.Read(ref _invocations);

    /// <summary>Runs git; a non-zero exit code does not throw.</summary>
    /// <param name="maxOutputChars">Beyond this length the process is killed and a truncated result returned.</param>
    public async Task<GitResult> RunAsync(string workingDirectory, IReadOnlyList<string> args, CancellationToken ct = default, int? maxOutputChars = null)
    {
        await _slots.WaitAsync(ct);
        Interlocked.Increment(ref _invocations);
        try
        {
            using var process = Start(workingDirectory, args);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(_timeout);
            try
            {
                process.StandardInput.Close();
                var stderr = process.StandardError.ReadToEndAsync(linked.Token);
                var (stdout, truncated) = await ReadAsync(process.StandardOutput, maxOutputChars, linked.Token);
                if (truncated)
                    Kill(process);
                await process.WaitForExitAsync(linked.Token);
                return new GitResult(truncated ? 0 : process.ExitCode, stdout, await stderr, truncated);
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                ct.ThrowIfCancellationRequested();
                throw new GitException(UiText.Of(TextCodes.GitTimeout, ("command", string.Join(' ', args))));
            }
        }
        finally
        {
            _slots.Release();
        }
    }

    /// <summary>Runs git and returns standard output.</summary>
    /// <exception cref="GitException">The exit code is not zero.</exception>
    public async Task<string> RunCheckedAsync(string workingDirectory, IReadOnlyList<string> args, CancellationToken ct = default)
    {
        var result = await RunAsync(workingDirectory, args, ct);
        return result.ExitCode == 0
            ? result.StdOut
            : throw new GitException(result.StdErr.Trim() is { Length: > 0 } error
                ? UiText.Raw(error)
                : UiText.Of(TextCodes.GitExit, ("code", result.ExitCode)));
    }

    private static Process Start(string workingDirectory, IReadOnlyList<string> args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["LC_ALL"] = "C";
        string[] fixedArgs = ["-c", "core.fsmonitor=false", "-c", "core.quotepath=false", "-c", "diff.autoRefreshIndex=false",
            "-c", "log.showSignature=false", "-c", "diff.suppressBlankEmpty=false"];
        foreach (var arg in fixedArgs.Concat(args))
            start.ArgumentList.Add(arg);

        try
        {
            return Process.Start(start) ?? throw new GitException(UiText.Of(TextCodes.GitStartFailed));
        }
        catch (Win32Exception e)
        {
            throw new GitException(new UiText(TextCodes.GitStartFailed, Cause: UiText.Raw(e.Message)));
        }
    }

    private static async Task<(string Text, bool Truncated)> ReadAsync(StreamReader reader, int? limit, CancellationToken ct)
    {
        var text = new StringBuilder();
        var buffer = new char[16 * 1024];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), ct)) > 0)
        {
            text.Append(buffer, 0, read);
            if (text.Length > limit)
                return (text.ToString(0, limit.Value), true);
        }

        return (text.ToString(), false);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // The process has already exited
        }
        catch (Win32Exception)
        {
        }
    }
}
