using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Storage;

/// <summary>Stores a timeline per repository (JSON Lines); a later line with the same Id replaces an earlier one.</summary>
public sealed class TimelineStore(string dataDirectory)
{
    private const int Capacity = 2000;
    private static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    private sealed class Log
    {
        public List<ActivityEntry> Entries { get; } = [];

        public int FileLines { get; set; }

        public bool NeedsRewrite { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Log> _logs = [];

    /// <summary>Appends entries and returns what was actually stored (possibly merged with older entries).</summary>
    public IReadOnlyList<ActivityEntry> Append(string repositoryId, IReadOnlyList<ActivityEntry> entries)
    {
        if (entries.Count == 0)
            return [];

        lock (_gate)
        {
            var log = Load(repositoryId);
            var stored = entries.Select(entry => Add(log.Entries, entry)).ToList();
            Trim(log.Entries);

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath(repositoryId))!);
            if (log.NeedsRewrite || log.FileLines + stored.Count > Capacity * 2)
            {
                var temporary = FilePath(repositoryId) + ".tmp";
                File.WriteAllLines(temporary, log.Entries.Select(Serialize));
                File.Move(temporary, FilePath(repositoryId), overwrite: true);
                log.FileLines = log.Entries.Count;
                log.NeedsRewrite = false;
            }
            else
            {
                File.AppendAllLines(FilePath(repositoryId), stored.Select(Serialize));
                log.FileLines += stored.Count;
            }

            return stored;
        }
    }

    /// <summary>Reads the latest entries, newest first.</summary>
    public IReadOnlyList<ActivityEntry> Read(string repositoryId, int limit)
    {
        lock (_gate)
        {
            var entries = Load(repositoryId).Entries;
            return entries.AsEnumerable().Reverse().Take(limit).ToList();
        }
    }

    /// <summary>Deletes a repository's timeline.</summary>
    public void Delete(string repositoryId)
    {
        lock (_gate)
        {
            _logs.Remove(repositoryId);
            if (File.Exists(FilePath(repositoryId)))
                File.Delete(FilePath(repositoryId));
        }
    }

    private Log Load(string repositoryId)
    {
        if (_logs.TryGetValue(repositoryId, out var log))
            return log;

        _logs[repositoryId] = log = new Log();
        var path = FilePath(repositoryId);
        if (!File.Exists(path))
            return log;

        var latest = new Dictionary<string, (int Line, ActivityEntry Entry)>();
        var text = File.ReadAllText(path);
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            log.FileLines++;
            try
            {
                if (JsonSerializer.Deserialize<ActivityEntry>(line, Options) is { } entry)
                    latest[entry.Id] = (log.FileLines, entry);
            }
            catch (JsonException)
            {
                log.NeedsRewrite = true;
            }
        }

        // A killed process can leave half a line; appending to it would glue the new entry onto it
        log.NeedsRewrite |= text.Length > 0 && !text.EndsWith('\n');
        log.Entries.AddRange(latest.Values.OrderBy(v => v.Line).Select(v => v.Entry));
        Trim(log.Entries);
        return log;
    }

    private static ActivityEntry Add(List<ActivityEntry> entries, ActivityEntry entry)
    {
        // Entries without a path are bulk summaries and must not overwrite each other
        if (IsEdit(entry.Kind) && entry.Path is not null)
        {
            for (var i = entries.Count - 1; i >= 0 && entry.Time - entries[i].Time < MergeWindow; i--)
            {
                var old = entries[i];
                if (old.WorktreeId != entry.WorktreeId || old.Path != entry.Path)
                    continue;

                if (IsEdit(old.Kind))
                {
                    entry = entry with { Id = old.Id, Kind = old.Kind };
                    entries.RemoveAt(i);
                }

                break;
            }
        }

        entries.Add(entry);
        return entry;
    }

    private static bool IsEdit(ActivityKind kind) => kind is ActivityKind.FileChanged or ActivityKind.FileModified;

    private static void Trim(List<ActivityEntry> entries)
    {
        if (entries.Count > Capacity)
            entries.RemoveRange(0, entries.Count - Capacity);
    }

    private static string Serialize(ActivityEntry entry) => JsonSerializer.Serialize(entry, Options);

    private string FilePath(string repositoryId) => Path.Combine(dataDirectory, "timeline", repositoryId + ".jsonl");
}
