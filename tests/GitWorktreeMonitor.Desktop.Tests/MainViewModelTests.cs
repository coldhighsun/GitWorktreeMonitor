using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Desktop.Services;
using GitWorktreeMonitor.Desktop.ViewModels;

namespace GitWorktreeMonitor.Desktop.Tests;

public sealed class MainViewModelTests : IAsyncLifetime
{
    private MonitorFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        Localizer.Instance.Language = Languages.English;
        _fixture = await MonitorFixture.CreateAsync();
    }

    public async ValueTask DisposeAsync() => await _fixture.DisposeAsync();

    [Fact]
    public void ShowsTheRepositoryItsWorktreesAndTheOverlap()
    {
        var vm = _fixture.CreateViewModel();
        Assert.True(vm.HasRepo);
        var repo = Assert.Single(vm.Repos);
        Assert.True(repo.IsSelected);
        Assert.Equal(2, vm.WorktreeRows.Count);
        Assert.Contains(vm.WorktreeRows, c => c.Label == "feature");
        Assert.NotNull(repo.OverlapText);
    }

    [Fact]
    public void SelectingAWorktreeListsItsFiles()
    {
        var vm = _fixture.CreateViewModel();
        vm.WorktreeRows.Single(c => c.Label == "feature").Select.Execute(null);
        Assert.Equal("feature", vm.FilesTitle);
        Assert.Contains(vm.FileRows, r => r.Path == "src/extra.cs");
        vm.SelectScopeCommand.Execute("base");
        Assert.True(vm.IsBaseScope);
        Assert.Contains(vm.FileRows, r => r.Path == "docs/readme.md");
    }

    [Fact]
    public async Task SelectingAFileLoadsItsDiff()
    {
        var vm = _fixture.CreateViewModel();
        vm.WorktreeRows.Single(c => c.Label == "feature").Select.Execute(null);
        vm.FileRows.Single(r => r.Path == "src/extra.cs").Activate.Execute(null);
        await WaitAsync(() => vm.DiffRows.Count > 0);
        Assert.Equal("src/extra.cs", vm.DiffHeader);
        Assert.Contains(vm.DiffRows, r => r.IsAdded && r.Text == "new");
    }

    [Fact]
    public void TreeViewGroupsFilesByFolderAndCollapses()
    {
        var vm = _fixture.CreateViewModel();
        vm.WorktreeRows.Single(c => c.Label == "feature").Select.Execute(null);
        vm.SelectScopeCommand.Execute("base");
        vm.TreeView = true;
        var dir = vm.FileRows.First(r => r.IsDir && r.Path == "docs");
        Assert.Contains(vm.FileRows, r => r.Path == "docs/readme.md");
        dir.Activate.Execute(null);
        Assert.DoesNotContain(vm.FileRows, r => r.Path == "docs/readme.md");
    }

    [Fact]
    public void TopologyTabBuildsTheRuler()
    {
        var vm = _fixture.CreateViewModel();
        vm.SetViewCommand.Execute("graph");
        Assert.True(vm.IsTopologyTab);
        Assert.NotEmpty(vm.RulerRows);
        Assert.True(vm.RulerRows[0].IsBase);
        Assert.Empty(vm.WorktreeRows);
    }

    [Fact]
    public void SwitchingTheLanguageTranslatesTheWindowState()
    {
        var vm = _fixture.CreateViewModel();
        Assert.Equal("Add", vm.AddButtonText);
        vm.SetLanguageCommand.Execute(Languages.Simplified);
        Assert.Equal("添加", vm.AddButtonText);
        Assert.True(vm.IsSimplified);
        vm.SetLanguageCommand.Execute(Languages.Traditional);
        Assert.Equal("新增", vm.AddButtonText);
        Assert.Contains("個檔案", vm.AttentionTitle);
    }

    [Fact]
    public async Task AddingAWrongPathShowsATranslatedError()
    {
        var vm = _fixture.CreateViewModel();
        vm.AddPath = Path.Combine(_fixture.Repo.Container, "missing");
        await vm.AddRepositoryCommand.ExecuteAsync(null);
        Assert.StartsWith("Directory not found", vm.AddError);
        vm.AddPath = "";
        await vm.AddRepositoryCommand.ExecuteAsync(null);
        Assert.Equal("Enter a repository path.", vm.AddError);
    }

    [Fact]
    public async Task SettingsRejectBadValuesAndKeepTheField()
    {
        var vm = _fixture.CreateViewModel();
        vm.PollSeconds = "1";
        await vm.SaveSettingsCommand.ExecuteAsync(null);
        Assert.NotNull(vm.SettingsError);
        Assert.Equal("1", vm.PollSeconds);
        vm.PollSeconds = "10";
        await vm.SaveSettingsCommand.ExecuteAsync(null);
        Assert.Null(vm.SettingsError);
        Assert.Equal(10, _fixture.Monitor.GetSettings().PollSeconds);
    }

    [Fact]
    public async Task BaseBranchCanBeSetAndRejected()
    {
        var vm = _fixture.CreateViewModel();
        vm.BaseBranchText = "nope";
        await vm.ApplyBaseCommand.ExecuteAsync(null);
        Assert.StartsWith("Branch not found", vm.RepoError);
        vm.BaseBranchText = "main";
        await vm.ApplyBaseCommand.ExecuteAsync(null);
        Assert.Null(vm.RepoError);
    }

    [Fact]
    public async Task RemovingARepositoryAsksFirst()
    {
        var vm = _fixture.CreateViewModel();
        vm.Confirm = _ => Task.FromResult(false);
        await vm.RemoveRepositoryCommand.ExecuteAsync(null);
        Assert.Single(_fixture.Monitor.GetRepositories());
        vm.Confirm = _ => Task.FromResult(true);
        await vm.RemoveRepositoryCommand.ExecuteAsync(null);
        Assert.Empty(_fixture.Monitor.GetRepositories());
    }

    [Fact]
    public void AlertsRespectPreferencesAndMuting()
    {
        var vm = _fixture.CreateViewModel();
        var repoId = vm.Repos[0].Id;
        var shown = new List<string>();
        vm.IsWindowActive = () => true;
        vm.Toast = (title, _, _) => shown.Add(title);
        Alert Make(AlertKind kind) => new("k", kind, repoId, null, "repo", UiText.Raw("body"), DateTimeOffset.Now);

        vm.Handle(new AlertRaised(Make(AlertKind.NewCommit)));
        Assert.Single(shown);
        vm.NotifyNewCommit = false;
        vm.Handle(new AlertRaised(Make(AlertKind.NewCommit)));
        Assert.Single(shown);
        vm.MuteRepo = true;
        vm.Handle(new AlertRaised(Make(AlertKind.Idle)));
        Assert.Single(shown);
    }

    [Fact]
    public void BackgroundAlertsGoToTheSystemFirst()
    {
        var vm = _fixture.CreateViewModel();
        var system = new List<string>();
        var toasts = 0;
        vm.IsWindowActive = () => false;
        vm.SystemNotify = (title, _) => { system.Add(title); return true; };
        vm.Toast = (_, _, _) => toasts++;
        vm.Handle(new AlertRaised(new Alert("k", AlertKind.Idle, vm.Repos[0].Id, null, "repo", UiText.Raw("b"), DateTimeOffset.Now)));
        Assert.Single(system);
        Assert.Equal(0, toasts);
        vm.SystemNotify = (_, _) => false;
        vm.Handle(new AlertRaised(new Alert("k", AlertKind.Idle, vm.Repos[0].Id, null, "repo", UiText.Raw("b"), DateTimeOffset.Now)));
        Assert.Equal(1, toasts);
    }

    [Fact]
    public void ThemeAndLanguageChoicesArePersisted()
    {
        var prefs = new UiPrefs();
        var vm = _fixture.CreateViewModel(prefs);
        vm.SetThemeCommand.Execute("Dark");
        vm.SetLanguageCommand.Execute(Languages.Traditional);
        var saved = new UiPrefsStore(_fixture.DataDirectory).Load();
        Assert.Equal(ThemeChoice.Dark, saved.Theme);
        Assert.Equal(Languages.Traditional, saved.Language);
        Assert.True(vm.IsThemeDark);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }
}
