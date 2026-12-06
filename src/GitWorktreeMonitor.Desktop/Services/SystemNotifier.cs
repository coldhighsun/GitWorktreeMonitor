using System.Diagnostics;
using System.Text;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>Shows a notification of the operating system with the tools every desktop brings along.</summary>
public static class SystemNotifier
{
    /// <summary>Tries to show a notification; false when this system has no way to do it.</summary>
    public static bool Show(string title, string body)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                var script = $"display notification \"{EscapeAppleScript(body)}\" with title \"{EscapeAppleScript(title)}\"";
                return Run("osascript", ["-e", script]);
            }

            if (OperatingSystem.IsLinux())
                return Run("notify-send", ["--app-name=GitWorktreeMonitor", "--", title, body]);

            if (OperatingSystem.IsWindows())
            {
                var command = WindowsToastScript(title, body);
                var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
                return Run("powershell.exe", ["-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand", encoded]);
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }

        return false;
    }

    internal static string EscapeAppleScript(string text) =>
        text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");

    internal static string WindowsToastScript(string title, string body)
    {
        // The text never becomes part of the script: the toast XML travels as base64, which holds no quote character
        // of any kind (PowerShell also reads the curly quotes as quotes), and the script decodes it
        static string Xml(string text) => System.Security.SecurityElement.Escape(text) ?? "";
        var xml = $"<toast><visual><binding template=\"ToastGeneric\"><text>{Xml(title)}</text><text>{Xml(body)}</text></binding></visual></toast>";
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));
        return "[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] > $null;"
            + "[Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] > $null;"
            + "$d = New-Object Windows.Data.Xml.Dom.XmlDocument;"
            + $"$d.LoadXml([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{encoded}')));"
            + "$t = [Windows.UI.Notifications.ToastNotification]::new($d);"
            + "[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('GitWorktreeMonitor').Show($t)";
    }

    private static bool Run(string file, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info);
        return process is not null;
    }
}
