using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>One calendar day of timeline entries.</summary>
/// <param name="Key">Sortable local day.</param>
/// <param name="When">"today", "yesterday" or "date".</param>
/// <param name="Time">Time of the first entry.</param>
/// <param name="Entries">Entries, newest first.</param>
public sealed record DayGroup(string Key, string When, DateTimeOffset Time, List<ActivityEntry> Entries);

/// <summary>Which timeline entries to show and how to group them by day.</summary>
public static class TimelineLogic
{
    /// <summary>The groups of activity kinds the user can switch on and off.</summary>
    public static IReadOnlyList<string> Groups { get; } = ["files", "commits", "structure"];

    /// <summary>How many entries one "load earlier" adds.</summary>
    public const int Page = 300;

    /// <summary>The most entries the monitor keeps.</summary>
    public const int Max = 2000;

    /// <summary>The group an activity kind belongs to.</summary>
    public static string GroupOf(ActivityKind kind) => kind switch
    {
        ActivityKind.Committed => "commits",
        ActivityKind.HeadMoved or ActivityKind.BranchSwitched or ActivityKind.WorktreeAdded or ActivityKind.WorktreeRemoved => "structure",
        _ => "files",
    };

    /// <summary>Keeps the entries that match the filter.</summary>
    public static List<ActivityEntry> Filter(IEnumerable<ActivityEntry> entries, string worktreeId, ISet<string> groups, string query)
    {
        var needle = query.Trim();
        return entries.Where(e =>
            (worktreeId.Length == 0 || e.WorktreeId == worktreeId)
            && groups.Contains(GroupOf(e.Kind))
            && (needle.Length == 0
                || Contains(e.Path, needle) || Contains(e.WorktreeName, needle) || Contains(e.Detail, needle))).ToList();
    }

    private static bool Contains(string? text, string needle) =>
        text?.Contains(needle, StringComparison.CurrentCultureIgnoreCase) == true;

    /// <summary>Splits entries (newest first) into runs of one local calendar day.</summary>
    public static List<DayGroup> GroupByDay(IEnumerable<ActivityEntry> entries, DateTimeOffset now)
    {
        var today = Key(now);
        var yesterday = Key(now.AddDays(-1));
        var groups = new List<DayGroup>();
        foreach (var entry in entries)
        {
            var key = Key(entry.Time);
            if (groups.Count > 0 && groups[^1].Key == key)
                groups[^1].Entries.Add(entry);
            else
                groups.Add(new DayGroup(key, key == today ? "today" : key == yesterday ? "yesterday" : "date", entry.Time, [entry]));
        }

        return groups;
    }

    /// <summary>The next number of entries to ask for; null when everything the monitor keeps is already asked for.</summary>
    public static int? NextLimit(int limit) => limit >= Max ? null : Math.Min(limit + Page, Max);

    private static string Key(DateTimeOffset time) => time.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
