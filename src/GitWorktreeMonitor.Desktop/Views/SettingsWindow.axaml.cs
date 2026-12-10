using Avalonia.Controls;
using Avalonia.Interactivity;
using GitWorktreeMonitor.Desktop.Services;

namespace GitWorktreeMonitor.Desktop.Views;

/// <summary>The settings of the program, in pages.</summary>
public sealed partial class SettingsWindow : Window
{
    private static readonly string[] Pages = ["general", "monitoring", "notifications", "about"];

    /// <summary>Creates the window.</summary>
    public SettingsWindow()
    {
        InitializeComponent();
        Icon = AppIcon.Shared;
    }

    /// <summary>Shows a page.</summary>
    /// <param name="page">"general", "monitoring", "notifications" or "about".</param>
    public void ShowPage(string page)
    {
        var index = Math.Max(0, Array.IndexOf(Pages, page));
        Control[] panels = [GeneralPage, MonitoringPage, NotificationsPage, AboutPage];
        Button[] tabs = [GeneralTab, MonitoringTab, NotificationsTab, AboutTab];
        for (var i = 0; i < panels.Length; i++)
        {
            panels[i].IsVisible = i == index;
            tabs[i].Classes.Set("selected", i == index);
        }
    }

    private void OnTab(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page })
            ShowPage(page);
    }
}
