using Avalonia.Controls;

namespace GitWorktreeMonitor.Desktop.Views;

/// <summary>The worktree list with the details of the selected worktree.</summary>
public sealed partial class WorktreesView : UserControl
{
    /// <summary>Creates the view.</summary>
    public WorktreesView() => InitializeComponent();

    /// <summary>The width of the worktree list.</summary>
    public double ListWidth
    {
        get => Columns.ColumnDefinitions[0].ActualWidth is > 0 and var width ? width : Columns.ColumnDefinitions[0].Width.Value;
        set => Columns.ColumnDefinitions[0].Width = new GridLength(value);
    }
}
