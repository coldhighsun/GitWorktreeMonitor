using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core;
using GitWorktreeMonitor.Desktop.Services;
using GitWorktreeMonitor.Desktop.ViewModels;
using GitWorktreeMonitor.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GitWorktreeMonitor.Desktop.Tests;

/// <summary>A real monitor over a temp repository with two worktrees that overlap on one file.</summary>
public sealed class MonitorFixture : IAsyncDisposable
{
    private readonly ServiceProvider _services;
    private readonly string _data;

    private MonitorFixture(TestRepo repo, ServiceProvider services, string data)
    {
        Repo = repo;
        _services = services;
        _data = data;
        Monitor = services.GetRequiredService<IMonitorService>();
    }

    public TestRepo Repo { get; }

    public IMonitorService Monitor { get; }

    public string DataDirectory => _data;

    public static async Task<MonitorFixture> CreateAsync()
    {
        var repo = await TestRepo.CreateAsync();
        repo.Write("src/app.cs", "one\ntwo\nthree\nfour\nfive\n");
        await repo.CommitAllAsync("add app");
        var other = await repo.AddWorktreeAsync("feature", "feature");
        repo.Write("src/app.cs", "one\nTWO\nthree\nfour\nfive\n");
        repo.Write("src/app.cs", "one\nTWO changed\nthree\nfour\nfive\n", other);
        repo.Write("docs/readme.md", "docs\n", other);
        await repo.CommitAllAsync("feature work", other);
        repo.Write("src/extra.cs", "new\n", other);

        var data = Path.Combine(repo.Container, "data");
        var services = new ServiceCollection().AddLogging().AddWorktreeMonitor(o => o.DataDirectory = data).BuildServiceProvider();
        foreach (var hosted in services.GetServices<IHostedService>())
            await hosted.StartAsync(CancellationToken.None);

        var fixture = new MonitorFixture(repo, services, data);
        await fixture.Monitor.AddRepositoryAsync(repo.Root);
        return fixture;
    }

    public MainViewModel CreateViewModel(UiPrefs? prefs = null)
    {
        var store = new UiPrefsStore(_data);
        var vm = new MainViewModel(Monitor, null, store, prefs ?? new UiPrefs(), action => action());
        vm.Handle(new Synchronized(Monitor.GetRepositories()));
        return vm;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var hosted in _services.GetServices<IHostedService>())
            await hosted.StopAsync(CancellationToken.None);
        await _services.DisposeAsync();
        Repo.Dispose();
    }
}
