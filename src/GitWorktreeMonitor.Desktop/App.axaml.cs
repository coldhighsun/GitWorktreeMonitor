using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core;
using GitWorktreeMonitor.Desktop.Services;
using GitWorktreeMonitor.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GitWorktreeMonitor.Desktop;

public sealed class App : Application
{
    private ServiceProvider? _services;
    private InstanceLock? _lock;
    private TrayService? _tray;
    private MainViewModel? _vm;
    private readonly CancellationTokenSource _cts = new();

    /// <summary>
    /// The longest the program waits for the monitor to stop before it ends anyway.
    /// </summary>
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var options = LaunchOptions.Parse(desktop.Args ?? []);
            var window = Start(options, desktop);
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => Stop();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private Window Start(LaunchOptions options, IClassicDesktopStyleApplicationLifetime desktop)
    {
        var dataDirectory = options.DataDirectory ?? new MonitorOptions().DataDirectory;
        var store = new UiPrefsStore(dataDirectory);
        var prefs = store.Load();
        Localizer.Instance.Language = prefs.Language ?? Languages.For(CultureInfo.CurrentUICulture);
        ThemeService.Apply(prefs.Theme);

        // Two copies would write the same configuration and timelines
        _lock = InstanceLock.TryAcquire(dataDirectory);
        if (_lock is null)
            return Views.Dialogs.Notice(Localizer.Instance.T("desktop.alreadyRunning"));

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWorktreeMonitor(o => o.DataDirectory = dataDirectory);
        _services = services.BuildServiceProvider();

        // The monitor reads the repositories in the background, so starting it does not hold the window back
        foreach (var hosted in _services.GetServices<IHostedService>())
            hosted.StartAsync(_cts.Token).GetAwaiter().GetResult();

        UpdateChecker? updater = null;
        if (!options.NoUpdateCheck && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GWM_NO_UPDATE_CHECK")))
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"GitWorktreeMonitor/{AppVersion.Current}");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            updater = new UpdateChecker(http, _services.GetRequiredService<ILoggerFactory>().CreateLogger<UpdateChecker>());
        }

        var monitor = _services.GetRequiredService<IMonitorService>();
        var vm = new MainViewModel(monitor, updater, store, prefs, action => Dispatcher.UIThread.Post(action));
        _vm = vm;
        var window = new MainWindow(vm, prefs, store);
        if (TrayService.IsSupported)
        {
            try
            {
                _tray = new TrayService(this, vm, window.Restore, () => { window.Restore(); vm.OpenSettingsCommand.Execute("general"); }, () => window.Quit(desktop));
                window.HasTray = true;
            }
            catch (Exception e) when (e is PlatformNotSupportedException or InvalidOperationException or ArgumentException)
            {
                // A system without a tray just closes the window as usual
            }
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await foreach (var monitorEvent in monitor.SubscribeAsync(_cts.Token))
                    Dispatcher.UIThread.Post(() => vm.Handle(monitorEvent));
            }
            catch (OperationCanceledException)
            {
            }
        });
        _ = Task.Run(async () =>
        {
            // GitHub may not have answered yet; ask once more a little later
            if (!await vm.CheckForUpdateAsync(_cts.Token))
            {
                await Task.Delay(TimeSpan.FromSeconds(8), _cts.Token);
                await vm.CheckForUpdateAsync(_cts.Token);
            }
        }, _cts.Token);
        return window;
    }

    private void Stop()
    {
        _cts.Cancel();
        _vm?.FlushSettings();
        _tray?.Dispose();
        _lock?.Dispose();
        if (_services is null)
            return;

        // Stopping runs on the thread pool: waiting for it here on the window's thread must not depend on that thread to finish it
        var allStopped = true;
        foreach (var hosted in _services.GetServices<IHostedService>())
        {
            try
            {
                // A service that does not stop in time is left behind, and the others still get their turn
                if (!Task.Run(() => hosted.StopAsync(CancellationToken.None)).Wait(StopTimeout))
                {
                    allStopped = false;
                }
            }
            catch (AggregateException e) when (e.InnerExceptions.All(inner => inner is OperationCanceledException or ObjectDisposedException or IOException))
            {
                // The program is ending; a service that fails while stopping has nothing left to report to
            }
        }

        // Disposing under a service that is still stopping would only make the two collide; the process ends right after anyway
        if (allStopped)
        {
            _services.Dispose();
        }
    }
}

/// <summary>Command-line options, the same ones the console tool has where they make sense for a window.</summary>
/// <param name="DataDirectory">Directory for configuration and timelines.</param>
/// <param name="NoUpdateCheck">Do not look for a newer release.</param>
public sealed record LaunchOptions(string? DataDirectory, bool NoUpdateCheck)
{
    /// <summary>Reads <c>--data-dir &lt;directory&gt;</c> (or <c>--data-dir=&lt;directory&gt;</c>) and <c>--no-update-check</c>.</summary>
    public static LaunchOptions Parse(IReadOnlyList<string> args)
    {
        string? dataDirectory = null;
        var noUpdateCheck = false;
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == "--no-update-check")
                noUpdateCheck = true;
            else if (args[i] == "--data-dir" && i + 1 < args.Count)
                dataDirectory = Path.GetFullPath(args[++i]);
            else if (args[i].StartsWith("--data-dir=", StringComparison.Ordinal))
                dataDirectory = Path.GetFullPath(args[i]["--data-dir=".Length..]);
        }

        return new LaunchOptions(dataDirectory, noUpdateCheck);
    }
}
