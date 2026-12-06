using System.ComponentModel;
using System.Diagnostics;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>The operating system families the shell commands differ on.</summary>
public enum OsKind
{
    /// <summary>Windows.</summary>
    Windows,

    /// <summary>macOS.</summary>
    MacOS,

    /// <summary>Linux and other Unix systems.</summary>
    Linux,
}

/// <summary>A program to start; the arguments are passed one by one, never through a shell.</summary>
/// <param name="FileName">The program.</param>
/// <param name="Args">The arguments.</param>
/// <param name="WorkingDirectory">The directory it starts in, or null.</param>
public sealed record LaunchCommand(string FileName, IReadOnlyList<string> Args, string? WorkingDirectory = null);

/// <summary>Opens a folder in the file manager or a terminal; only starts other programs and never touches the folder.</summary>
public static class SystemShell
{
    /// <summary>The system this program runs on.</summary>
    public static OsKind Current =>
        OperatingSystem.IsWindows() ? OsKind.Windows : OperatingSystem.IsMacOS() ? OsKind.MacOS : OsKind.Linux;

    /// <summary>The commands that show a folder in the file manager, in the order they are tried.</summary>
    public static IReadOnlyList<LaunchCommand> RevealCommands(string directory, OsKind os) => os switch
    {
        OsKind.Windows => [new("explorer.exe", [directory])],
        OsKind.MacOS => [new("open", [directory])],
        _ => [new("xdg-open", [directory])],
    };

    /// <summary>The commands that open a terminal in a folder, in the order they are tried.</summary>
    public static IReadOnlyList<LaunchCommand> TerminalCommands(string directory, OsKind os) => os switch
    {
        OsKind.Windows =>
        [
            new("wt.exe", ["-d", directory]),
            new("cmd.exe", ["/c", "start", "", "cmd.exe"], directory),
        ],
        OsKind.MacOS => [new("open", ["-a", "Terminal", directory])],
        _ =>
        [
            new("x-terminal-emulator", [], directory),
            new("gnome-terminal", [], directory),
            new("konsole", [], directory),
            new("xfce4-terminal", [], directory),
            new("xterm", [], directory),
        ],
    };

    /// <summary>Shows a folder in the file manager; false when it does not exist or nothing started.</summary>
    public static bool Reveal(string directory) => Run(directory, RevealCommands(directory, Current));

    /// <summary>Opens a terminal in a folder; false when it does not exist or nothing started.</summary>
    public static bool OpenTerminal(string directory) => Run(directory, TerminalCommands(directory, Current));

    private static bool Run(string directory, IReadOnlyList<LaunchCommand> commands)
    {
        if (!Directory.Exists(directory))
            return false;

        foreach (var command in commands)
        {
            var info = new ProcessStartInfo(command.FileName)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var arg in command.Args)
                info.ArgumentList.Add(arg);
            if (command.WorkingDirectory is not null)
                info.WorkingDirectory = command.WorkingDirectory;

            try
            {
                using var process = Process.Start(info);
                if (process is null)
                    continue;

                // Launchers such as xdg-open end quickly and report a failure by their exit code; a terminal stays running
                if (process.WaitForExit(1500) && process.ExitCode != 0)
                    continue;

                return true;
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
            {
            }
        }

        return false;
    }
}
