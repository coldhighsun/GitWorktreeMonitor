using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Storage;

/// <summary>Persisted configuration.</summary>
public sealed record MonitorConfig(List<RepositoryConfig> Repositories, MonitorSettings Settings);

/// <summary>Reads and writes <c>config.json</c> in the data directory.</summary>
public sealed class ConfigStore(string dataDirectory)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Lock _gate = new();
    private readonly string _path = Path.Combine(dataDirectory, "config.json");

    /// <summary>Loads the configuration; a corrupt file is renamed to <c>.bad</c> and defaults are returned.</summary>
    public MonitorConfig Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path))
                return Default();

            try
            {
                var config = JsonSerializer.Deserialize<MonitorConfig>(File.ReadAllText(_path), Options);
                if (config is { Repositories: not null })
                {
                    config.Repositories.RemoveAll(r => r is not { Id: not null, Path: not null });
                    return config with { Settings = config.Settings ?? new MonitorSettings() };
                }
            }
            catch (JsonException)
            {
            }

            File.Move(_path, _path + ".bad", overwrite: true);
            return Default();
        }
    }

    /// <summary>Saves the configuration atomically.</summary>
    public void Save(MonitorConfig config)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(dataDirectory);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(config, Options));
            File.Move(temporary, _path, overwrite: true);
        }
    }

    private static MonitorConfig Default() => new([], new MonitorSettings());
}
