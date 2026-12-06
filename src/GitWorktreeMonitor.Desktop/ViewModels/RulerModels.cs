using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GitWorktreeMonitor.Desktop.ViewModels;

/// <summary>What a mark on a ruler track looks like.</summary>
public enum MarkKind
{
    /// <summary>A faint vertical guide at a stop.</summary>
    Guide,

    /// <summary>A horizontal line.</summary>
    Line,

    /// <summary>The short connector where a lane leaves the base branch.</summary>
    Elbow,

    /// <summary>A filled dot.</summary>
    Point,

    /// <summary>A ring: a commit of a lane.</summary>
    Hollow,

    /// <summary>A small text.</summary>
    Text,
}

/// <summary>A drawn element of a ruler track.</summary>
public sealed class MarkVM
{
    /// <summary>What it is.</summary>
    public required MarkKind Kind { get; init; }

    /// <summary>Left edge.</summary>
    public double X { get; init; }

    /// <summary>Top edge.</summary>
    public double Y { get; init; }

    /// <summary>Width.</summary>
    public double W { get; init; }

    /// <summary>Height.</summary>
    public double H { get; init; }

    /// <summary>Text of a text mark.</summary>
    public string Text { get; init; } = "";

    /// <summary>Tooltip.</summary>
    public string? Tip { get; init; }

    /// <summary>Part of the base branch, drawn in the accent colour.</summary>
    public bool Main { get; init; }

    /// <summary>A bar: guide, line or elbow.</summary>
    public bool IsBar => Kind is MarkKind.Guide or MarkKind.Line or MarkKind.Elbow;

    /// <summary>A faint guide.</summary>
    public bool IsGuide => Kind == MarkKind.Guide;

    /// <summary>A dot or ring.</summary>
    public bool IsDot => Kind is MarkKind.Point or MarkKind.Hollow;

    /// <summary>A ring.</summary>
    public bool IsHollow => Kind == MarkKind.Hollow;

    /// <summary>A text.</summary>
    public bool IsText => Kind == MarkKind.Text;
}

/// <summary>A worktree button on the ruler.</summary>
public sealed class ChipVM
{
    /// <summary>Label.</summary>
    public required string Name { get; init; }

    /// <summary>Tooltip.</summary>
    public string Tip { get; init; } = "";

    /// <summary>Whether it changed recently.</summary>
    public bool IsActive { get; init; }

    /// <summary>Whether it is selected.</summary>
    public bool IsSelected { get; init; }

    /// <summary>"Missing" badge.</summary>
    public string? MissingBadge { get; init; }

    /// <summary>"Error" badge.</summary>
    public string? ErrorBadge { get; init; }

    /// <summary>"3 uncommitted" badge.</summary>
    public string? UncommittedBadge { get; init; }

    /// <summary>Selects the worktree.</summary>
    public required ICommand Select { get; init; }
}

/// <summary>A piece of the status column of a ruler row.</summary>
/// <param name="Text">The text.</param>
/// <param name="Class">Colour class: "plus", "minus", "muted", "merged", "synced", "fastForward", "diverged" or "behind".</param>
/// <param name="Tip">Tooltip.</param>
public sealed record StatusPart(string Text, string Class, string? Tip = null)
{
    /// <summary>Green.</summary>
    public bool Plus => Class is "plus" or "synced";

    /// <summary>Red.</summary>
    public bool Minus => Class is "minus";

    /// <summary>Quiet.</summary>
    public bool Muted => Class is "muted" or "behind";

    /// <summary>Warning colour.</summary>
    public bool Warn => Class is "diverged" or "merged";

    /// <summary>Accent colour.</summary>
    public bool Accent => Class is "fastForward";
}

/// <summary>A commit line under a ruler row.</summary>
/// <param name="Sha">Short id.</param>
/// <param name="Subject">Subject.</param>
/// <param name="Time">Relative time.</param>
public sealed record CommitRowVM(string Sha, string Subject, TimeAgo Time);

/// <summary>One row of the ruler: the base branch or a lane.</summary>
public sealed partial class RulerRowVM : ObservableObject
{
    /// <summary>Identity that keeps the open state across redraws.</summary>
    public required string Key { get; init; }

    /// <summary>The base branch row.</summary>
    public bool IsBase { get; init; }

    /// <summary>Branch name of the base row.</summary>
    public string? BaseName { get; init; }

    /// <summary>Worktrees of the row.</summary>
    public IReadOnlyList<ChipVM> Chips { get; init; } = [];

    /// <summary>Status pieces.</summary>
    public IReadOnlyList<StatusPart> Status { get; init; } = [];

    /// <summary>Marks of the track.</summary>
    public IReadOnlyList<MarkVM> Marks { get; init; } = [];

    /// <summary>Commit counts between stops (base row only).</summary>
    public IReadOnlyList<MarkVM> Gaps { get; init; } = [];

    /// <summary>Width of the track.</summary>
    public double TrackWidth { get; init; }

    /// <summary>Whether the row has commits to list.</summary>
    public bool CanToggle { get; init; }

    /// <summary>The commit list goes above the row.</summary>
    public bool Above { get; init; }

    /// <summary>The commit list is open.</summary>
    [ObservableProperty]
    private bool _isOpen;

    /// <summary>The commits listed, oldest first.</summary>
    [ObservableProperty]
    private IReadOnlyList<CommitRowVM> _commits = [];

    /// <summary>"show N earlier commits" text; null when all are shown.</summary>
    [ObservableProperty]
    private string? _moreText;

    /// <summary>Toggle glyph.</summary>
    public string Glyph => IsOpen ? (Above ? "▴" : "▾") : "▸";

    /// <summary>The commit list shown above the row.</summary>
    public bool ShowAbove => IsOpen && Above;

    /// <summary>The commit list shown below the row.</summary>
    public bool ShowBelow => IsOpen && !Above;

    /// <summary>Opens or closes the commit list.</summary>
    public ICommand? Toggle { get; init; }

    /// <summary>Shows all commits.</summary>
    public ICommand? ShowAll { get; init; }

    partial void OnIsOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(Glyph));
        OnPropertyChanged(nameof(ShowAbove));
        OnPropertyChanged(nameof(ShowBelow));
    }
}
