using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using GitWorktreeMonitor.Core;
using GitWorktreeMonitor.Desktop.Services;

namespace GitWorktreeMonitor.Desktop.Views;

/// <summary>Small modal dialogs built in code.</summary>
public static class Dialogs
{
    /// <summary>Asks a yes/no question.</summary>
    public static async Task<bool> ConfirmAsync(Window owner, string message)
    {
        var l = Localizer.Instance;
        var window = Create(l.T("desktop.ok"), 420);
        var result = false;
        var ok = new Button { Content = l.T("desktop.ok"), MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = l.T("desktop.cancel"), MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => { result = true; window.Close(); };
        cancel.Click += (_, _) => window.Close();
        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } },
            },
        };
        await window.ShowDialog(owner);
        return result;
    }

    /// <summary>Shows version, author, license and links.</summary>
    public static async Task AboutAsync(Window owner)
    {
        var l = Localizer.Instance;
        var window = Create(l.T("ui.about"), 420);
        Button Link(string text, string url)
        {
            var button = new Button { Content = text, Classes = { "link" } };
            button.Click += (_, _) => ShellLauncher.OpenUrl(url);
            return button;
        }

        var close = new Button { Content = l.T("ui.close"), HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        close.Click += (_, _) => window.Close();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, RowSpacing = 6 };
        var rows = new (string Key, Control Value)[]
        {
            ("ui.about.version", new TextBlock { Text = "v" + AppVersion.Current }),
            ("ui.about.author", new TextBlock { Text = AppVersion.Author }),
            ("ui.about.license", new TextBlock { Text = AppVersion.License }),
            ("ui.about.repository", Link(AppVersion.RepositoryUrl, AppVersion.RepositoryUrl)),
            ("ui.about.feedback", Link(l.T("ui.about.issues"), AppVersion.RepositoryUrl + "/issues")),
        };
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = l.T(rows[i].Key), Opacity = 0.7 };
            Grid.SetRow(label, i);
            Grid.SetRow(rows[i].Value, i);
            Grid.SetColumn(rows[i].Value, 1);
            grid.Children.Add(label);
            grid.Children.Add(rows[i].Value);
        }

        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 14,
            Children = { new TextBlock { Text = l.T("ui.about"), FontSize = 18, FontWeight = Avalonia.Media.FontWeight.SemiBold }, grid, new TextBlock { Text = AppVersion.Copyright, Opacity = 0.7 }, close },
        };
        await window.ShowDialog(owner);
    }

    /// <summary>A window with a message that ends the program when it is closed.</summary>
    public static Window Notice(string message)
    {
        var window = Create("Git Worktree Monitor", 380);
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.ShowInTaskbar = true;
        var ok = new Button { Content = Localizer.Instance.T("desktop.ok"), MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => window.Close();
        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children = { new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, ok },
        };
        return window;
    }

    private static Window Create(string title, double width) => new()
    {
        Title = title,
        Width = width,
        SizeToContent = SizeToContent.Height,
        CanResize = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        ShowInTaskbar = false,
    };
}
