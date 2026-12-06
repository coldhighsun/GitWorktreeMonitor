using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using GitWorktreeMonitor.Desktop.ViewModels;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>The tray icon: shows whether lines overlap, and brings the window back.</summary>
public sealed class TrayService : IDisposable
{
    private readonly TrayIcon _icon;
    private readonly MainViewModel _vm;
    private readonly Action _show;
    private readonly Action _settings;
    private readonly Action _quit;
    private readonly Action _languageChanged;
    private readonly NativeMenuItem _showItem = new();
    private readonly NativeMenuItem _settingsItem = new();
    private readonly NativeMenuItem _quitItem = new();
    private TrayState? _shown;
    private WindowIcon? _normalIcon;
    private WindowIcon? _alertIcon;

    /// <summary>Creates the icon and puts it in the tray.</summary>
    public TrayService(Application application, MainViewModel vm, Action show, Action settings, Action quit)
    {
        _vm = vm;
        _show = show;
        _settings = settings;
        _quit = quit;
        _showItem.Click += (_, _) => _show();
        _settingsItem.Click += (_, _) => _settings();
        _quitItem.Click += (_, _) => _quit();
        _icon = new TrayIcon { IsVisible = true, Menu = [_showItem, _settingsItem, new NativeMenuItemSeparator(), _quitItem] };
        _icon.Clicked += (_, _) => _show();
        TrayIcon.SetIcons(application, [_icon]);
        vm.StateChanged += Update;
        _languageChanged = () => Dispatcher.UIThread.Post(() => { _shown = null; Update(); });
        Localizer.Instance.LanguageChanged += _languageChanged;
        Update();
    }

    /// <summary>Whether this system can show a tray icon; Linux is left out because its tray needs a host many desktops lack.</summary>
    public static bool IsSupported => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    private void Update()
    {
        var state = new TrayState(_vm.RepoCount, _vm.OverlapTotal, _vm.HasRegionOverlap);
        if (_shown == state)
            return;

        var l = Localizer.Instance;
        _shown = state;
        _icon.Icon = state.Alert ? _alertIcon ??= AppIcon.Create(true) : _normalIcon ??= AppIcon.Create(false);
        _icon.ToolTipText = state.Tooltip(l);

        // The native menu is created once; later updates only change the texts of its items
        _showItem.Header = l.T("desktop.tray.show");
        _settingsItem.Header = l.T("desktop.tray.settings");
        _quitItem.Header = l.T("desktop.tray.quit");
    }

    /// <summary>Takes the icon out of the tray.</summary>
    public void Dispose()
    {
        _vm.StateChanged -= Update;
        Localizer.Instance.LanguageChanged -= _languageChanged;
        _icon.IsVisible = false;
        _icon.Dispose();
    }
}
