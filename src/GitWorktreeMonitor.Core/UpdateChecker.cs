using System.Globalization;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace GitWorktreeMonitor.Core;

/// <summary>A newer release found on GitHub.</summary>
/// <param name="Latest">The version of the release without the "v" prefix.</param>
/// <param name="Url">The web page of the release.</param>
public sealed record UpdateInfo(string Latest, string Url);

/// <summary>Looks up the latest GitHub release and remembers whether it is newer than the running version.</summary>
public sealed class UpdateChecker(HttpClient http, ILogger<UpdateChecker> logger)
{
    /// <summary>The endpoint that describes the latest non-prerelease release.</summary>
    public const string LatestReleaseUrl = "https://api.github.com/repos/" + AppVersion.RepositoryPath + "/releases/latest";

    /// <summary>The newer release, or null when there is none or the check has not finished or failed.</summary>
    public UpdateInfo? Available { get; private set; }

    /// <summary>Queries GitHub once; never throws except on cancellation.</summary>
    /// <param name="currentVersion">The running version.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<UpdateInfo?> CheckAsync(string currentVersion, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(LatestReleaseUrl, ct);
            response.EnsureSuccessStatusCode();
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);

            var tag = json.RootElement.GetProperty("tag_name").GetString();
            var url = json.RootElement.GetProperty("html_url").GetString();
            if (tag is null || url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                return null;

            if (IsNewer(currentVersion, tag))
                Available = new UpdateInfo(tag.TrimStart('v', 'V'), url);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogDebug(e, "Update check failed");
        }

        return Available;
    }

    /// <summary>Whether <paramref name="latest"/> is a newer release than <paramref name="current"/>.</summary>
    /// <param name="current">The running version, for example "1.2.3-preview.0.5+abc".</param>
    /// <param name="latest">The release tag, for example "v1.2.3".</param>
    public static bool IsNewer(string? current, string? latest)
    {
        if (!TryParse(current, out var cur, out var curPre) || !TryParse(latest, out var lat, out var latPre))
            return false;

        var order = lat.CompareTo(cur);
        if (order != 0)
            return order > 0;

        // Same numbers: a release is newer than its own prerelease
        return curPre && !latPre;
    }

    private static bool TryParse(string? text, out Version version, out bool prerelease)
    {
        version = new Version();
        prerelease = false;
        var core = text?.Trim().TrimStart('v', 'V').Split('+')[0];
        if (string.IsNullOrEmpty(core))
            return false;

        var dash = core.IndexOf('-');
        prerelease = dash >= 0;
        if (prerelease)
            core = core[..dash];

        // Version requires at least major.minor
        if (!core.Contains('.'))
            core += ".0";
        return Version.TryParse(core, out version!);
    }
}
