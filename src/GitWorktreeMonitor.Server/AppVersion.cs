using System.Reflection;

namespace GitWorktreeMonitor.Server;

/// <summary>The version of the running application, as stamped by MinVer.</summary>
public static class AppVersion
{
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
