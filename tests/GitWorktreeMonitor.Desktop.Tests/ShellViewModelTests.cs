using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Desktop.Services;
using GitWorktreeMonitor.Desktop.ViewModels;

namespace GitWorktreeMonitor.Desktop.Tests;

public sealed class ShellViewModelTests : IAsyncLifetime
{
    private MonitorFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        Localizer.Instance.Language = Languages.English;
        _fixture = await MonitorFixture.CreateAsync();
    }

    public async ValueTask DisposeAsync() => await _fixture.DisposeAsync();

    [Fact]
    public void TheMainWorktreeComesFirstAndTheListCanBeFiltered()
    {
        var vm = _fixture.CreateViewModel();
        Assert.True(vm.WorktreeRows[0].IsMain);
        vm.WorktreeQuery = "feat";
        Assert.Equal(["feature"], vm.WorktreeRows.Select(r => r.Label));
        vm.WorktreeQuery = "zzz";
        Assert.Empty(vm.WorktreeRows);
        Assert.NotNull(vm.WorktreeListMessage);
        vm.WorktreeQuery = "";
        vm.SetQuickFilterCommand.Execute("overlap");
        Assert.True(vm.IsFilterOverlap);
        Assert.All(vm.WorktreeRows, r => Assert.NotNull(r.OverlapText));
    }

    [Fact]
    public void TheOverlapBarListsTheSharedFileAndJumpsToIt()
    {
        var vm = _fixture.CreateViewModel();
        Assert.True(vm.HasAttention);
        var item = Assert.Single(vm.AttentionItems);
        Assert.Equal("src/app.cs", item.Path);
        Assert.True(item.IsRegion);
        Assert.Contains("feature", item.Names);

        vm.SetViewCommand.Execute("activity");
        item.Open.Execute(null);
        Assert.True(vm.IsWorktreesView);
        Assert.Contains(vm.FileRows, r => r.Path == "src/app.cs" && r.IsSelected);
    }

    [Fact]
    public void TheFileListCanBeFiltered()
    {
        var vm = _fixture.CreateViewModel();
        vm.WorktreeRows.Single(r => r.Label == "feature").Select.Execute(null);
        Assert.Contains(vm.FileRows, r => r.Path == "src/extra.cs");
        vm.FileQuery = "extra";
        Assert.Equal(["src/extra.cs"], vm.FileRows.Select(r => r.Path));
        vm.FileQuery = "nothing-like-this";
        Assert.Empty(vm.FileRows);
        Assert.Equal("Nothing matches", vm.FilesMessage);
    }

    [Fact]
    public void TheViewChoiceIsRemembered()
    {
        var prefs = new UiPrefs();
        var vm = _fixture.CreateViewModel(prefs);
        vm.SetViewCommand.Execute("activity");
        Assert.True(vm.IsActivityView);
        Assert.False(vm.IsWorktreesView);
        Assert.Equal("activity", new UiPrefsStore(_fixture.DataDirectory).Load().View);
        Assert.Equal("activity", _fixture.CreateViewModel(new UiPrefsStore(_fixture.DataDirectory).Load()).View);
    }

    [Fact]
    public void ToggleSidebar_Executed_NarrowsAndWidensAndPersists()
    {
        var vm = _fixture.CreateViewModel(new UiPrefs());
        Assert.False(vm.IsSidebarCollapsed);
        Assert.Equal(MainViewModel.ExpandedSidebarWidth, vm.SidebarWidth);

        vm.ToggleSidebarCommand.Execute(null);

        Assert.True(vm.IsSidebarCollapsed);
        Assert.Equal(MainViewModel.CollapsedSidebarWidth, vm.SidebarWidth);
        Assert.False(new UiPrefsStore(_fixture.DataDirectory).Load().SidebarOpen);
        Assert.True(_fixture.CreateViewModel(new UiPrefsStore(_fixture.DataDirectory).Load()).IsSidebarCollapsed);

        vm.ToggleSidebarCommand.Execute(null);

        Assert.Equal(MainViewModel.ExpandedSidebarWidth, vm.SidebarWidth);
    }

    [Theory]
    [InlineData("repo", "R")]
    [InlineData("  zeta", "Z")]
    [InlineData("仓库", "仓")]
    [InlineData("", "?")]
    public void RepoItem_Initial_IsTheFirstLetterInUpperCase(string name, string expected)
    {
        var item = new RepoItem { Id = "1", Name = name, Path = "p", Select = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }) };

        Assert.Equal(expected, item.Initial);
    }

    [Fact]
    public void RepoItem_AlertDot_FollowsOverlapAndError()
    {
        var quiet = new RepoItem { Id = "1", Name = "a", Path = "p", Select = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }) };
        var warn = new RepoItem { Id = "2", Name = "b", Path = "p", OverlapText = "⚠ 1", Select = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }) };
        var bad = new RepoItem { Id = "3", Name = "c", Path = "p", OverlapText = "⚠ 1", OverlapBad = true, Select = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }) };
        var failed = new RepoItem { Id = "4", Name = "d", Path = "p", ErrorText = "error", Select = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }) };

        Assert.False(quiet.HasAlert);
        Assert.True(warn.HasAlert);
        Assert.False(warn.AlertBad);
        Assert.True(bad.AlertBad);
        Assert.True(failed.HasAlert);
        Assert.True(failed.AlertBad);
    }

    [Fact]
    public async Task TheDiffCanBeShownSideBySide()
    {
        var vm = _fixture.CreateViewModel();
        vm.WorktreeRows.Single(r => r.Label == "feature").Select.Execute(null);
        vm.SelectScopeCommand.Execute("base");
        vm.FileRows.Single(r => r.Path == "src/app.cs").Activate.Execute(null);
        await WaitAsync(() => vm.DiffRows.Count > 0);
        Assert.Empty(vm.SplitRows);
        vm.SetDiffModeCommand.Execute("split");
        Assert.NotEmpty(vm.SplitRows);
        Assert.Contains(vm.SplitRows, r => r.IsLine && r.Left.IsRemoved && r.Right.IsAdded);
        Assert.False(vm.IsDiffUnified);
        Assert.True(new UiPrefsStore(_fixture.DataDirectory).Load().DiffSplit);
    }

    [Fact]
    public async Task WorktreeActionsUseTheSelectedPath()
    {
        var vm = _fixture.CreateViewModel();
        var feature = vm.WorktreeRows.Single(r => r.Label == "feature");
        feature.Select.Execute(null);
        string? copied = null;
        string? revealed = null;
        string? terminal = null;
        vm.CopyText = text => { copied = text; return Task.CompletedTask; };
        vm.RevealFolder = path => { revealed = path; return true; };
        vm.OpenTerminalIn = path => { terminal = path; return false; };
        var failures = new List<string>();
        vm.Toast = (title, _, _) => failures.Add(title);

        await vm.CopyPathCommand.ExecuteAsync(null);
        vm.RevealWorktreeCommand.Execute(null);
        vm.OpenWorktreeTerminalCommand.Execute(null);

        Assert.Equal(feature.Path, copied);
        Assert.Equal(feature.Path, revealed);
        Assert.Equal(feature.Path, terminal);
        Assert.Equal(["Could not open"], failures);
    }

    [Fact]
    public async Task DroppedFoldersAreAddedAndFailuresAreShown()
    {
        var vm = _fixture.CreateViewModel();
        await _fixture.Monitor.RemoveRepositoryAsync(vm.Repos[0].Id, TestContext.Current.CancellationToken);
        vm.Handle(new Synchronized(_fixture.Monitor.GetRepositories()));
        Assert.False(vm.HasRepos);

        var failures = new List<string>();
        vm.Toast = (_, body, _) => failures.Add(body);
        var missing = Path.Combine(_fixture.Repo.Container, "missing");
        await vm.AddDroppedAsync([_fixture.Repo.Root, missing]);
        Assert.True(vm.HasRepos);
        Assert.Single(failures);
        Assert.Contains(missing, failures[0]);
    }

    [Fact]
    public async Task TypingInTheSettingsSavesAfterAShortPause()
    {
        var vm = _fixture.CreateViewModel();
        vm.SettingsDelay = TimeSpan.FromMilliseconds(40);
        vm.PollSeconds = "12";
        await WaitAsync(() => _fixture.Monitor.GetSettings().PollSeconds == 12);
        Assert.Null(vm.SettingsError);
    }

    [Fact]
    public void TheTrayFollowsTheOverlaps()
    {
        var vm = _fixture.CreateViewModel();
        var changes = 0;
        vm.StateChanged += () => changes++;
        Assert.Equal(1, vm.RepoCount);
        Assert.Equal(1, vm.OverlapTotal);
        Assert.True(vm.HasRegionOverlap);
        vm.Handle(new Synchronized(_fixture.Monitor.GetRepositories()));
        Assert.True(changes > 0);
    }

    [Fact]
    public void CloseToTrayIsSaved()
    {
        var vm = _fixture.CreateViewModel(new UiPrefs { CloseToTray = true });
        vm.CloseToTray = false;
        Assert.False(new UiPrefsStore(_fixture.DataDirectory).Load().CloseToTray);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }
}
