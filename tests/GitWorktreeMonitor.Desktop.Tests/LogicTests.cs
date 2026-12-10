using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Desktop;
using GitWorktreeMonitor.Desktop.Services;

namespace GitWorktreeMonitor.Desktop.Tests;

public sealed class LogicTests
{
    private static FileChange File(string path) => new(path, null, ChangeKind.Modified, 1, 0, false, "f");

    private static ActivityEntry Entry(string id, DateTimeOffset time, ActivityKind kind = ActivityKind.FileChanged, string path = "a.cs", string worktree = "w1") =>
        new(id, time, "r", worktree, "wt-" + worktree, kind, path, "");

    [Fact]
    public void FileTree_MergesChainsOfFolders()
    {
        var root = FileTree.Build([File("a/b/c/x.cs"), File("a/b/c/y.cs"), File("top.cs"), File("src/m.cs"), File("src/sub/n.cs")]);
        Assert.Contains("a/b/c", root.Dirs.Keys);
        Assert.Equal("a", root.Dirs["a/b/c"].Key);
        Assert.Equal(2, root.Dirs["a/b/c"].Count);
        Assert.Equal(["top.cs"], root.Files.Select(f => f.Path));
        Assert.Contains("sub", root.Dirs["src"].Dirs.Keys);
    }

    [Fact]
    public void Timeline_FilterNarrowsByWorktreeGroupAndText()
    {
        var now = DateTimeOffset.Now;
        var entries = new[]
        {
            Entry("1", now, path: "src/Alpha.cs"),
            Entry("2", now, ActivityKind.Committed, path: "x", worktree: "w2"),
            Entry("3", now, ActivityKind.BranchSwitched, path: "y"),
        };
        var all = new HashSet<string>(TimelineLogic.Groups);
        Assert.Equal(3, TimelineLogic.Filter(entries, "", all, "").Count);
        Assert.Equal(["2"], TimelineLogic.Filter(entries, "w2", all, "").Select(e => e.Id));
        Assert.Equal(["2"], TimelineLogic.Filter(entries, "", new HashSet<string> { "commits" }, "").Select(e => e.Id));
        Assert.Equal(["1"], TimelineLogic.Filter(entries, "", all, " alpha ").Select(e => e.Id));
    }

    [Fact]
    public void Timeline_GroupsByLocalDay()
    {
        var now = new DateTimeOffset(2026, 5, 10, 12, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 5, 10)));
        var groups = TimelineLogic.GroupByDay(
            [Entry("1", now), Entry("2", now.AddHours(-1)), Entry("3", now.AddDays(-1)), Entry("4", now.AddDays(-5))], now);
        Assert.Equal(["today", "yesterday", "date"], groups.Select(g => g.When));
        Assert.Equal(2, groups[0].Entries.Count);
    }

    [Fact]
    public void Timeline_NextLimitStopsAtTheMaximum()
    {
        Assert.Equal(600, TimelineLogic.NextLimit(300));
        Assert.Equal(2000, TimelineLogic.NextLimit(1900));
        Assert.Null(TimelineLogic.NextLimit(2000));
    }

    [Fact]
    public void LaunchOptions_ReadDataDirAndUpdateSwitch()
    {
        var options = LaunchOptions.Parse(["--data-dir", "dir", "--no-update-check"]);
        Assert.True(options.NoUpdateCheck);
        Assert.Equal(Path.GetFullPath("dir"), options.DataDirectory);
        Assert.Equal(Path.GetFullPath("x"), LaunchOptions.Parse(["--data-dir=x"]).DataDirectory);
        Assert.Null(LaunchOptions.Parse([]).DataDirectory);
    }

    [Fact]
    public void UiPrefs_SurviveARoundTripAndDamagedFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gwm-ui-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new UiPrefsStore(dir);
            Assert.Equal(ThemeChoice.System, store.Load().Theme);
            store.Save(new UiPrefs { Theme = ThemeChoice.Dark, Language = "zhHant", TreeView = true });
            var loaded = store.Load();
            Assert.Equal(ThemeChoice.Dark, loaded.Theme);
            Assert.Equal("zhHant", loaded.Language);
            Assert.True(loaded.TreeView);
            System.IO.File.WriteAllText(Path.Combine(dir, "ui.json"), "{ not json");
            Assert.Equal(ThemeChoice.System, store.Load().Theme);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void UiPrefs_OldFileWithoutSidebarAndFileListWidth_GetsDefaults()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gwm-ui-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(Path.Combine(dir, "ui.json"), """{ "Theme": "Dark", "ListWidth": 350 }""");

            var loaded = new UiPrefsStore(dir).Load();

            Assert.Equal(350, loaded.ListWidth);
            Assert.True(loaded.SidebarOpen);
            Assert.Equal(300, loaded.FileListWidth);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Notifier_EscapesTextForTheScriptLanguages()
    {
        Assert.Equal("a \\\"b\\\" \\\\ c d", SystemNotifier.EscapeAppleScript("a \"b\" \\ c\nd"));
    }
}

public sealed class ArchitectureTests
{
    [Fact]
    public void Desktop_UsesTheCoreInProcessWithoutAspNet() =>
        Assert.DoesNotContain(typeof(App).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("Microsoft.AspNetCore"));
}
