using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Storage;

namespace GitWorktreeMonitor.Core.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gwm-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }

    private static ActivityEntry Entry(string id, int seconds, string path = "a.cs", ActivityKind kind = ActivityKind.FileModified) =>
        new(id, Snapshots.T0.AddSeconds(seconds), "repo", "wt", "wt", kind, kind == ActivityKind.Committed ? null : path, "");

    [Fact]
    public void Config_MissingFile_Default()
    {
        var config = new ConfigStore(_dir).Load();

        Assert.Empty(config.Repositories);
        Assert.Equal(5, config.Settings.IdleMinutes);
    }

    [Fact]
    public void MonitorOptions_Default_PollsEverySixtySeconds()
    {
        var options = new MonitorOptions();

        Assert.Equal(TimeSpan.FromSeconds(60), options.PollInterval);
    }

    [Fact]
    public void Config_OldFileWithoutNewSettings_GetsDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "config.json"), """{ "repositories": [], "settings": { "idleMinutes": 9 } }""");

        var settings = new ConfigStore(_dir).Load().Settings;

        Assert.Equal(9, settings.IdleMinutes);
        Assert.Null(settings.PollSeconds);
        Assert.Null(settings.ActiveMinutes);
        Assert.Equal(["node_modules", "bin", "obj"], settings.IgnoredDirectories);
    }

    [Fact]
    public void Config_NewSettingsRoundTrip()
    {
        var settings = new MonitorSettings(7, 30, 15, ["dist", ".venv"]);
        new ConfigStore(_dir).Save(new MonitorConfig([], settings));

        var loaded = new ConfigStore(_dir).Load().Settings;

        Assert.Equal(7, loaded.IdleMinutes);
        Assert.Equal(30, loaded.PollSeconds);
        Assert.Equal(15, loaded.ActiveMinutes);
        Assert.Equal(["dist", ".venv"], loaded.IgnoredDirectories);
    }

    [Fact]
    public void Config_RoundTrips()
    {
        new ConfigStore(_dir).Save(new MonitorConfig([new RepositoryConfig("id", "C:/中文 仓库", "dev")], new MonitorSettings(9)));

        var loaded = new ConfigStore(_dir).Load();

        Assert.Equal(new RepositoryConfig("id", "C:/中文 仓库", "dev"), Assert.Single(loaded.Repositories));
        Assert.Equal(9, loaded.Settings.IdleMinutes);
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("")]
    public void Config_Corrupt_RenamedToBadAndDefault(string content)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "config.json"), content);

        var config = new ConfigStore(_dir).Load();

        Assert.Empty(config.Repositories);
        Assert.Equal(content, File.ReadAllText(Path.Combine(_dir, "config.json.bad")));
    }

    [Fact]
    public void Timeline_MergesWithin30s()
    {
        var store = new TimelineStore(_dir);
        store.Append("repo", [Entry("first", 0, kind: ActivityKind.FileChanged)]);

        var stored = Assert.Single(store.Append("repo", [Entry("second", 29)]));

        Assert.Equal("first", stored.Id);
        Assert.Equal(ActivityKind.FileChanged, stored.Kind);
        Assert.Equal(Snapshots.T0.AddSeconds(29), stored.Time);
        Assert.Equal(stored, Assert.Single(store.Read("repo", 10)));
        Assert.Equal(stored, Assert.Single(new TimelineStore(_dir).Read("repo", 10)));
    }

    [Fact]
    public void Timeline_SeparatesAfter30s()
    {
        var store = new TimelineStore(_dir);
        store.Append("repo", [Entry("first", 0)]);
        store.Append("repo", [Entry("second", 30)]);

        Assert.Equal(["second", "first"], store.Read("repo", 10).Select(e => e.Id));
    }

    [Fact]
    public void Timeline_DoesNotMergeAcrossRevertOrOtherFiles()
    {
        var store = new TimelineStore(_dir);
        store.Append("repo", [Entry("1", 0), Entry("2", 1, "b.cs")]);
        store.Append("repo", [Entry("3", 2, kind: ActivityKind.FileReverted)]);
        store.Append("repo", [Entry("4", 3, kind: ActivityKind.FileChanged)]);

        Assert.Equal(["4", "3", "2", "1"], store.Read("repo", 10).Select(e => e.Id));
    }

    [Fact]
    public void Timeline_DoesNotMergeSummaries()
    {
        var store = new TimelineStore(_dir);
        store.Append("repo", [Entry("1", 0) with { Path = null, Detail = "25 个文件" }]);
        store.Append("repo", [Entry("2", 1) with { Path = null, Detail = "30 个文件" }]);

        Assert.Equal(["2", "1"], store.Read("repo", 10).Select(e => e.Id));
    }

    [Fact]
    public void Timeline_KeepsLatest2000()
    {
        var store = new TimelineStore(_dir);
        for (var batch = 0; batch < 9; batch++)
            store.Append("repo", Enumerable.Range(batch * 500, 500).Select(i => Entry($"{i}", i, $"f{i}")).ToList());

        foreach (var reader in new[] { store, new TimelineStore(_dir) })
        {
            var all = reader.Read("repo", int.MaxValue);
            Assert.Equal(2000, all.Count);
            Assert.Equal("4499", all[0].Id);
        }

        Assert.True(File.ReadAllLines(Path.Combine(_dir, "timeline", "repo.jsonl")).Length <= 4000);
    }

    [Fact]
    public void Timeline_SkipsCorruptLine()
    {
        var store = new TimelineStore(_dir);
        store.Append("repo", [Entry("good", 0)]);
        File.AppendAllText(Path.Combine(_dir, "timeline", "repo.jsonl"), "{}\nnot json\n{\"id\":\"half");

        var reloaded = new TimelineStore(_dir);
        Assert.Equal("good", Assert.Single(reloaded.Read("repo", 10)).Id);
        reloaded.Append("repo", [Entry("next", 100)]);

        Assert.Equal(["next", "good"], new TimelineStore(_dir).Read("repo", 10).Select(e => e.Id));
    }

    [Fact]
    public void Timeline_SurvivesReload()
    {
        new TimelineStore(_dir).Append("repo", [Entry("a", 0, kind: ActivityKind.Committed)]);

        Assert.Equal(ActivityKind.Committed, Assert.Single(new TimelineStore(_dir).Read("repo", 10)).Kind);
    }

    [Fact]
    public void Timeline_ReadsLinesWithoutText()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "timeline"));
        File.WriteAllText(Path.Combine(_dir, "timeline", "repo.jsonl"),
            """{"id":"old","time":"2026-01-01T12:00:00+00:00","repositoryId":"repo","worktreeId":"wt","worktreeName":"wt","kind":"FileChanged","path":null,"detail":"25 个文件"}""" + Environment.NewLine);

        var entry = Assert.Single(new TimelineStore(_dir).Read("repo", 10));

        Assert.Equal("25 个文件", entry.Detail);
        Assert.Null(entry.Text);
    }

    [Fact]
    public void Timeline_RoundTripsText()
    {
        var text = new UiText(TextCodes.ActivityBulk, new Dictionary<string, string> { ["count"] = "25" }, ["a", "b"]);
        new TimelineStore(_dir).Append("repo", [Entry("1", 0) with { Path = null, Text = text }]);

        var loaded = Assert.Single(new TimelineStore(_dir).Read("repo", 10)).Text!;

        Assert.Equal(TextCodes.ActivityBulk, loaded.Code);
        Assert.Equal("25", loaded.Args!["count"]);
        Assert.Equal(["a", "b"], loaded.Items);
    }

    [Fact]
    public void Timeline_Delete()
    {
        var store = new TimelineStore(_dir);
        store.Append("repo", [Entry("a", 0)]);

        store.Delete("repo");

        Assert.Empty(store.Read("repo", 10));
        Assert.Empty(new TimelineStore(_dir).Read("repo", 10));
    }
}
