using System.Reflection;

namespace GitWorktreeMonitor.Server;

/// <summary>The version of the running application, as stamped by MinVer.</summary>
public static class AppVersion
{
    /// <summary>The GitHub repository in owner/name form.</summary>
    public const string RepositoryPath = "coldhighsun/GitWorktreeMonitor";

    /// <summary>The web page of the repository.</summary>
    public const string RepositoryUrl = "https://github.com/" + RepositoryPath;

    /// <summary>The author of the application.</summary>
    public const string Author = "coldhighsun";

    /// <summary>The license the application is published under.</summary>
    public const string License = "MIT";

    /// <summary>The copyright notice.</summary>
    public const string Copyright = "Copyright (c) 2026 " + Author;

    /// <summary>The version without build metadata, or "unknown" when the assembly carries none.</summary>
    public static string Current { get; } =
        Normalize(typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>Drops the "+sha" build metadata from an informational version.</summary>
    /// <param name="informationalVersion">The raw informational version.</param>
    public static string Normalize(string? informationalVersion)
    {
        var version = informationalVersion?.Split('+')[0].Trim();
        return string.IsNullOrEmpty(version) ? "unknown" : version;
    }
}
