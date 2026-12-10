using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using GitWorktreeMonitor.Desktop.Services;
using GitWorktreeMonitor.Desktop.ViewModels;

namespace GitWorktreeMonitor.Desktop.Views;

/// <summary>The dialog that adds a repository by its folder.</summary>
public sealed partial class AddRepositoryWindow : Window
{
    /// <summary>Creates the dialog.</summary>
    public AddRepositoryWindow()
    {
        InitializeComponent();
        Icon = AppIcon.Shared;
    }

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        PathBox.Focus();
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Localizer.Instance.T("desktop.chooseFolder"),
            AllowMultiple = false,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path && DataContext is MainViewModel vm)
            vm.AddPath = path;
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
