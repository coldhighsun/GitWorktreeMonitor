using System.Security.Cryptography;
using System.Text;

namespace GitWorktreeMonitor.Git;

/// <summary>Path normalization and stable identifiers derived from paths.</summary>
public static class PathIds
{
    /// <summary>Makes the path absolute and trims the trailing separator.</summary>
    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>Short identifier of a path; case-insensitive on Windows.</summary>
    public static string For(string path)
    {
        var normalized = Normalize(path);
        if (OperatingSystem.IsWindows())
            normalized = normalized.ToLowerInvariant();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..12];
    }
}
