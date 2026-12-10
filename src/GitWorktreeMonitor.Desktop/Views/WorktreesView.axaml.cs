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
        set => Columns.ColumnDefinitions[0].Width = new GridLength(double.IsFinite(value) && value > 0 ? value : 320);
    }

    /// <summary>
    /// The width of the file list next to the diff; a value that is not a usable width (for example from a damaged
    /// preferences file) gives the default, and a narrow one is raised to the smallest width of the column.
    /// </summary>
    public double FileListWidth
    {
        // The splitter sets an absolute width, which is what the user chose even when the window is too narrow to show all of it
        get => FilesColumns.ColumnDefinitions[0] is { Width.IsAbsolute: true } column ? column.Width.Value : FilesColumns.ColumnDefinitions[0].ActualWidth;
        set
        {
            var column = FilesColumns.ColumnDefinitions[0];
            column.Width = new GridLength(double.IsFinite(value) ? Math.Max(value, column.MinWidth) : DefaultFileListWidth);
        }
    }

    private const double DefaultFileListWidth = 300;
}
