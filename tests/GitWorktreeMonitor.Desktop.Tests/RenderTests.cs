using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using GitWorktreeMonitor.Desktop.Services;
using GitWorktreeMonitor.Desktop.ViewModels;

[assembly: AvaloniaTestApplication(typeof(GitWorktreeMonitor.Desktop.Tests.HeadlessApp))]

namespace GitWorktreeMonitor.Desktop.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Draws the real window headlessly; set GWM_SCREENSHOTS to a directory to keep the pictures.</summary>
public sealed class RenderTests
{
    [Fact]
    public async Task Window_RendersInEveryLanguageAndTheme()
    {
        await using var fixture = await MonitorFixture.CreateAsync();
        // One session for all cases: a second headless session in the same process does not come up
        // Never disposed: stopping the headless session blocks while the window timers are alive, and the process ends right after the run
        var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        var cases = new[] { ("zh", "Light"), ("en", "Dark"), ("zhHant", "Dark"), ("en", "Light"), ("zh", "Dark"), ("zhHant", "Light") };
        await session.Dispatch(() =>
        {
            foreach (var (language, theme) in cases)
            {
                Localizer.Instance.Language = language;
                var prefs = new UiPrefs { Theme = Enum.Parse<ThemeChoice>(theme), TreeView = true };
                ThemeService.Apply(prefs.Theme);
                var vm = fixture.CreateViewModel(prefs);
                var window = new MainWindow(vm, prefs, new UiPrefsStore(fixture.DataDirectory));
                window.Show();
                vm.WorktreeRows.FirstOrDefault(c => c.Label == "feature")?.Select.Execute(null);
                vm.SelectScopeCommand.Execute("base");
                vm.FileRows.FirstOrDefault(r => !r.IsDir && r.Path == "src/app.cs")?.Activate.Execute(null);
                Settle();
                Capture(window, $"{language}-{theme}-worktrees");

                vm.DiffSplit = true;
                Settle();
                Capture(window, $"{language}-{theme}-split");
                vm.DiffSplit = false;

                vm.SetViewCommand.Execute("graph");
                Settle();
                Capture(window, $"{language}-{theme}-graph");
                vm.SetViewCommand.Execute("activity");
                Settle();
                Capture(window, $"{language}-{theme}-activity");
                vm.SetViewCommand.Execute("worktrees");

                var settings = new Views.SettingsWindow { DataContext = vm };
                settings.Show();
                foreach (var page in new[] { "general", "monitoring", "about" })
                {
                    settings.ShowPage(page);
                    Settle();
                    Capture(settings, $"{language}-{theme}-settings-{page}");
                }

                settings.Close();
                var add = new Views.AddRepositoryWindow { DataContext = vm };
                add.Show();
                Settle();
                Capture(add, $"{language}-{theme}-add");
                add.Close();

                // The page for a first start, with no repository
                var emptyVm = fixture.CreateViewModel(prefs);
                emptyVm.Handle(new Contracts.Synchronized([]));
                var empty = new MainWindow(emptyVm, prefs, new UiPrefsStore(fixture.DataDirectory));
                empty.Show();
                Settle();
                Capture(empty, $"{language}-{theme}-empty");
                empty.Close();
                emptyVm.Dispose();

                window.Close();
                vm.Dispose();
            }
        }, TestContext.Current.CancellationToken);
    }

    // The diff arrives from a background task and is delivered through the dispatcher
    private static void Settle()
    {
        for (var i = 0; i < 8; i++)
        {
            Thread.Sleep(40);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void Capture(Avalonia.Controls.Window window, string name)
    {
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("GWM_SCREENSHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
#pragma warning disable CS0618 // The overload with encoder options is not available in this version
            frame.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
        }
    }
}
