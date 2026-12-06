using System.Diagnostics;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>Opens web pages in the default browser.</summary>
public static class ShellLauncher
{
    /// <summary>Opens an https address; anything else is ignored.</summary>
    public static void OpenUrl(string url)
    {
        // Only GitHub pages are opened: the address of a release comes from a web answer
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !(uri.Host == "github.com" || uri.Host.EndsWith(".github.com", StringComparison.Ordinal)))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
        }
    }
}
