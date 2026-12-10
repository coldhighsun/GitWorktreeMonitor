using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using GitWorktreeMonitor.Desktop.Services;
using GitWorktreeMonitor.Desktop.ViewModels;
using GitWorktreeMonitor.Desktop.Views;

namespace GitWorktreeMonitor.Desktop;

public sealed partial class MainWindow : Window
{
    private readonly MainViewModel? _vm;
    private readonly UiPrefs? _prefs;
    private readonly UiPrefsStore? _store;
    private WindowNotificationManager? _toasts;
    private bool _quitting;

    /// <summary>Whether a tray icon exists, so closing the window can leave the program running.</summary>
    public bool HasTray { get; set; }

    /// <summary>Shows the window again after it was hidden in the tray.</summary>
    public void Restore()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Ends the program, also when closing the window would only hide it.</summary>
    public void Quit(Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
    {
        _quitting = true;
        desktop.Shutdown();
    }

    public MainWindow()
    {
        InitializeComponent();
        Icon = AppIcon.Shared;
    }

    public MainWindow(MainViewModel vm, UiPrefs prefs, UiPrefsStore store)
        : this()
    {
        _vm = vm;
        _prefs = prefs;
        _store = store;
        DataContext = vm;
        Width = prefs.WindowWidth;
        Height = prefs.WindowHeight;
        Worktrees.ListWidth = prefs.ListWidth;
        Worktrees.FileListWidth = prefs.FileListWidth;

        vm.CopyText = async text =>
        {
            if (Clipboard is { } clipboard)
                await clipboard.SetTextAsync(text);
        };
        vm.Confirm = message => Dialogs.ConfirmAsync(this, message);
        vm.ShowSettingsWindow = page =>
        {
            var window = new SettingsWindow { DataContext = vm };
            window.ShowPage(page);
            _ = window.ShowDialog(this);
        };
        vm.ShowAddDialog = () =>
        {
            var window = new AddRepositoryWindow { DataContext = vm };
            void Close() => window.Close();
            vm.RepositoryAdded += Close;
            window.Closed += (_, _) => vm.RepositoryAdded -= Close;
            _ = window.ShowDialog(this);
        };
        vm.IsWindowActive = () => IsActive;
        vm.Toast = (title, body, onClick) => _toasts?.Show(
            new Notification(title, body, NotificationType.Information, TimeSpan.FromSeconds(8), onClick: onClick));

        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => DropOverlay.IsVisible = false);
        AddHandler(DragDrop.DropEvent, OnDrop);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => vm.Tick();
        timer.Start();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _toasts = new WindowNotificationManager(this) { Position = NotificationPosition.BottomRight, MaxItems = 3 };
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Only the close button hides the window; quitting the system or the tray menu really closes it
        if (HasTray && _vm is { CloseToTray: true } && !_quitting && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            SavePrefs();
            Hide();
            return;
        }

        SavePrefs();
        base.OnClosing(e);
    }

    private void SavePrefs()
    {
        if (_prefs is null || _store is null)
            return;

        if (WindowState == WindowState.Normal)
        {
            _prefs.WindowWidth = Bounds.Width;
            _prefs.WindowHeight = Bounds.Height;
        }

        _prefs.ListWidth = Worktrees.ListWidth;
        _prefs.FileListWidth = Worktrees.FileListWidth;
        _store.Save(_prefs);
    }

    private static IEnumerable<IStorageItem> Items(DragEventArgs e) => e.DataTransfer.TryGetFiles() ?? [];

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var folders = DropPaths.Folders(Items(e).Select(i => i.TryGetLocalPath()));
        var accept = folders.Count > 0;
        e.DragEffects = accept ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.IsVisible = accept;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        DropOverlay.IsVisible = false;
        e.Handled = true;
        if (_vm is null)
            return;

        // An async void handler that throws would end the program
        try
        {
            await _vm.AddDroppedAsync(DropPaths.Folders(Items(e).Select(i => i.TryGetLocalPath())));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _vm.Toast(Localizer.Instance.T("ui.addRepository"), ex.Message, () => { });
        }
    }
}
