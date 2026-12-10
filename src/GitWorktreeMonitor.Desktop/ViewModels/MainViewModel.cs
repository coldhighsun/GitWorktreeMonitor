using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core;
using GitWorktreeMonitor.Desktop.Services;

namespace GitWorktreeMonitor.Desktop.ViewModels;

/// <summary>The state and actions of the main window; the desktop counterpart of the web page's app.js.</summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IMonitorService _monitor;
    private readonly UpdateChecker? _updater;
    private readonly UiPrefsStore _store;
    private readonly UiPrefs _prefs;
    private readonly Localizer _l = Localizer.Instance;
    private readonly Action<Action> _post;
    private readonly List<RepositorySnapshot> _repos = [];
    private readonly HashSet<string> _collapsedDirs = [];
    private readonly HashSet<string> _openRows = [];
    private readonly HashSet<string> _fullLists = [];
    private readonly List<TimeAgo> _clocks = [];
    private readonly RulerBuilder _rulerBuilder;

    private string? _repoId;
    private string? _worktreeId;
    private string? _path;
    private bool _baseScope;
    private bool _refreshing;
    private List<ActivityEntry> _timeline = [];
    private string? _timelineRepo;
    private int _timelineLimit = TimelineLogic.Page;
    private string _timelineWorktreeId = "";
    private string? _baseShownFor;
    private string? _worktreeBaseShownFor;
    private string? _diffKey;
    private string? _diffTarget;
    private int _diffVersion;
    private MonitorSettings _settings = new();
    private Exception? _addError;
    private Exception? _repoError;
    private Exception? _worktreeBaseError;
    private Exception? _settingsError;
    private bool _copied;
    private UpdateInfo? _update;
    private readonly Action _languageChanged;

    /// <summary>Creates the view model.</summary>
    /// <param name="monitor">The monitoring service.</param>
    /// <param name="updater">Checks for a newer release; null switches the check off.</param>
    /// <param name="store">Where the preferences are saved.</param>
    /// <param name="prefs">The preferences.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public MainViewModel(IMonitorService monitor, UpdateChecker? updater, UiPrefsStore store, UiPrefs prefs, Action<Action> post)
    {
        _monitor = monitor;
        _updater = updater;
        _store = store;
        _prefs = prefs;
        _post = post;
        _repoId = prefs.Repo;
        _rulerBuilder = new RulerBuilder(_l, _openRows, _fullLists, _clocks);
        _hideUnchanged = prefs.HideUnchanged;
        _treeView = prefs.TreeView;
        _sidebarOpen = prefs.SidebarOpen;
        _view = prefs.View is "graph" or "activity" ? prefs.View : "worktrees";
        _diffSplit = prefs.DiffSplit;
        _closeToTray = prefs.CloseToTray;
        _groupFiles = prefs.TimelineGroups.Contains("files");
        _groupCommits = prefs.TimelineGroups.Contains("commits");
        _groupStructure = prefs.TimelineGroups.Contains("structure");
        _notifyNewCommit = prefs.NotifyNewCommit;
        _notifyNewOverlap = prefs.NotifyNewOverlap;
        _notifyIdle = prefs.NotifyIdle;
        _theme = prefs.Theme;
        _version = "v" + AppVersion.Current;
        _settings = monitor.GetSettings();
        ShowSettings();
        _languageChanged = () => _post(OnLanguageChanged);
        _l.LanguageChanged += _languageChanged;
        // The first event of the monitor may come a moment later; the page must not show "no repository" until then
        _repos.AddRange(monitor.GetRepositories());
        Refresh();
    }

    /// <summary>Stops listening for language changes.</summary>
    public void Dispose()
    {
        _l.LanguageChanged -= _languageChanged;
        _saveDelay?.Cancel();
        _saveDelay?.Dispose();
    }

    /// <summary>Copies text to the clipboard; set by the window.</summary>
    public Func<string, Task> CopyText { get; set; } = _ => Task.CompletedTask;

    /// <summary>Asks the user to confirm; set by the window.</summary>
    public Func<string, Task<bool>> Confirm { get; set; } = _ => Task.FromResult(true);

    /// <summary>Opens the settings window on a page ("general", "monitoring", "notifications" or "about"); set by the window.</summary>
    public Action<string> ShowSettingsWindow { get; set; } = _ => { };

    /// <summary>Opens the dialog that adds a repository; set by the window.</summary>
    public Action ShowAddDialog { get; set; } = () => { };

    /// <summary>Raised after the repositories or their overlaps may have changed; the tray icon follows it.</summary>
    public event Action? StateChanged;

    /// <summary>Raised after a repository was added from the dialog.</summary>
    public event Action? RepositoryAdded;

    /// <summary>Shows a notification inside the window: title, body and what happens on a click.</summary>
    public Action<string, string, Action> Toast { get; set; } = (_, _, _) => { };

    /// <summary>Whether the window has the focus, so a notification can stay inside it.</summary>
    public Func<bool> IsWindowActive { get; set; } = () => false;

    /// <summary>Shows a notification of the operating system; false when that is not possible.</summary>
    public Func<string, string, bool> SystemNotify { get; set; } = SystemNotifier.Show;

    // ---- Languages and themes

    /// <summary>The current language code.</summary>
    public string Language => _l.Language;

    /// <summary>Simplified Chinese is selected.</summary>
    public bool IsSimplified => Language == Languages.Simplified;

    /// <summary>Traditional Chinese is selected.</summary>
    public bool IsTraditional => Language == Languages.Traditional;

    /// <summary>English is selected.</summary>
    public bool IsEnglish => Language == Languages.English;

    /// <summary>Switches the language and remembers it.</summary>
    [RelayCommand]
    private void SetLanguage(string language)
    {
        _prefs.Language = language;
        _store.Save(_prefs);
        _l.Language = language;
    }

    [ObservableProperty]
    private ThemeChoice _theme;

    /// <summary>Follow the system theme.</summary>
    public bool IsThemeSystem => Theme == ThemeChoice.System;

    /// <summary>Light theme.</summary>
    public bool IsThemeLight => Theme == ThemeChoice.Light;

    /// <summary>Dark theme.</summary>
    public bool IsThemeDark => Theme == ThemeChoice.Dark;

    partial void OnThemeChanged(ThemeChoice value)
    {
        _prefs.Theme = value;
        _store.Save(_prefs);
        ThemeService.Apply(value);
        OnPropertyChanged(nameof(IsThemeSystem));
        OnPropertyChanged(nameof(IsThemeLight));
        OnPropertyChanged(nameof(IsThemeDark));
    }

    /// <summary>Chooses a theme.</summary>
    [RelayCommand]
    private void SetTheme(string theme) => Theme = Enum.Parse<ThemeChoice>(theme);

    private void OnLanguageChanged()
    {
        _diffKey = _diffTarget = null;
        OnPropertyChanged(string.Empty);
        Refresh();
    }

    // ---- Current selection

    private RepositorySnapshot? CurrentRepo => _repos.FirstOrDefault(r => r.Id == _repoId);

    private WorktreeSnapshot? CurrentWorktree => CurrentRepo?.Worktrees.FirstOrDefault(w => w.Id == _worktreeId);

    // The "since base" view is unavailable without a base branch
    private DiffScope CurrentScope =>
        _baseScope && CurrentRepo is { } repo && CurrentWorktree is { } w && Fmt.BaseOf(repo, w) is not null && w.Ahead is not null
            ? DiffScope.Base
            : DiffScope.Uncommitted;

    private void SelectRepo(string id)
    {
        _repoId = id;
        _worktreeId = _path = null;
        _collapsedDirs.Clear();
        _prefs.Repo = id;
        _store.Save(_prefs);
        _repoError = null;
        Refresh();
    }

    private void SelectWorktree(string id)
    {
        if (_worktreeId != id)
        {
            _path = null;
            _collapsedDirs.Clear();
        }

        Choose(id);
        Refresh();
    }

    private void Choose(string id)
    {
        _worktreeId = id;
        if (_repoId is not null)
        {
            _prefs.Worktrees[_repoId] = id;
            _store.Save(_prefs);
        }
    }

    private void SelectFile(string path)
    {
        _path = path;
        Refresh();
    }

    private void OpenEntry(ActivityEntry entry) => OpenFile(entry.WorktreeId, entry.Path);

    private void OpenFile(string worktreeId, string? path)
    {
        if (CurrentRepo?.Worktrees.Any(w => w.Id == worktreeId) != true)
            return;

        Choose(worktreeId);
        _path = path;
        if (path is not null)
        {
            _baseScope = false;
            // Committed files only show up in the "since base" view
            var worktree = CurrentWorktree!;
            if (worktree.Uncommitted.All(f => f.Path != path) && worktree.SinceBase.Any(f => f.Path == path))
                _baseScope = true;
        }

        _collapsedDirs.Clear();
        // Clearing the filter must not refresh on its own; the refresh below does it once
        var wasRefreshing = _refreshing;
        _refreshing = true;
        FileQuery = "";
        _refreshing = wasRefreshing;
        _view = "worktrees";
        _prefs.View = _view;
        _store.Save(_prefs);
        NotifyViews();
        Refresh();
    }

    // ---- Events

    /// <summary>Applies one event of the monitor; call it on the UI thread.</summary>
    public void Handle(MonitorEvent monitorEvent)
    {
        switch (monitorEvent)
        {
            case Synchronized sync:
                _repos.Clear();
                _repos.AddRange(sync.Repositories);
                // Entries may have been missed, so read the timeline again; the filters stay as the user set them
                ReloadTimeline();
                Refresh();
                break;
            case RepositoryUpdated updated:
                Upsert(updated.Repository);
                Refresh();
                break;
            case RepositoryRemoved removed:
                _repos.RemoveAll(r => r.Id == removed.RepositoryId);
                // The same repository may be added again later, and then its timeline must be read again
                if (_timelineRepo == removed.RepositoryId)
                    _timelineRepo = null;
                Refresh();
                break;
            case ActivityRecorded recorded when recorded.Entry.RepositoryId == _timelineRepo:
                MergeTimeline([recorded.Entry]);
                ShowTimelineTools();
                RebuildTimelineRows();
                break;
            case AlertRaised raised:
                HandleAlert(raised.Alert);
                break;
        }
    }

    private void Upsert(RepositorySnapshot repo)
    {
        var index = _repos.FindIndex(r => r.Id == repo.Id);
        if (index < 0)
            _repos.Add(repo);
        else
            _repos[index] = repo;
    }

    /// <summary>Counts the clocks up: call once a second.</summary>
    public void Tick()
    {
        foreach (var clock in _clocks)
            clock.Refresh();
    }

    // ---- Rendering

    /// <summary>The repositories.</summary>
    public ObservableCollection<RepoItem> Repos { get; } = [];

    /// <summary>The rows of the worktree list, filtered and sorted.</summary>
    public ObservableCollection<WorktreeRowVM> WorktreeRows { get; } = [];

    /// <summary>The files that several worktrees change.</summary>
    public ObservableCollection<AttentionVM> AttentionItems { get; } = [];

    /// <summary>The rows of the ruler.</summary>
    public ObservableCollection<RulerRowVM> RulerRows { get; } = [];

    /// <summary>Worktrees the ruler cannot place.</summary>
    public ObservableCollection<ChipVM> RulerUnrelated { get; } = [];

    /// <summary>The rows of the file list.</summary>
    public ObservableCollection<FileRowVM> FileRows { get; } = [];

    /// <summary>The rows of the diff.</summary>
    public ObservableCollection<DiffRowVM> DiffRows { get; } = [];

    /// <summary>The rows of the side-by-side diff.</summary>
    public ObservableCollection<SplitRowVM> SplitRows { get; } = [];

    /// <summary>The rows of the timeline.</summary>
    public ObservableCollection<TimelineRowVM> TimelineRows { get; } = [];

    /// <summary>The worktrees the timeline can be narrowed to.</summary>
    public ObservableCollection<OptionItem> TimelineWorktrees { get; } = [];

    [ObservableProperty]
    private bool _hasRepos;

    /// <summary>
    /// Whether the sidebar is wide, with names and texts; otherwise it is a narrow strip of icons. Remembered between runs.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSidebarCollapsed))]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    private bool _sidebarOpen = true;

    /// <summary>
    /// Whether the sidebar is the narrow strip.
    /// </summary>
    public bool IsSidebarCollapsed => !SidebarOpen;

    /// <summary>
    /// The width of the sidebar.
    /// </summary>
    public double SidebarWidth => SidebarOpen ? ExpandedSidebarWidth : CollapsedSidebarWidth;

    /// <summary>
    /// The width of the sidebar with names and texts.
    /// </summary>
    public const double ExpandedSidebarWidth = 236;

    /// <summary>
    /// The width of the sidebar as a narrow strip of icons.
    /// </summary>
    public const double CollapsedSidebarWidth = 56;

    /// <summary>
    /// Saves the choice of showing or hiding the repository list.
    /// </summary>
    /// <param name="value">The new choice.</param>
    partial void OnSidebarOpenChanged(bool value)
    {
        _prefs.SidebarOpen = value;
        _store.Save(_prefs);
    }

    /// <summary>
    /// Shows the repository list when hidden, and hides it when shown.
    /// </summary>
    [RelayCommand]
    private void ToggleSidebar() => SidebarOpen = !SidebarOpen;

    [ObservableProperty]
    private bool _hasRepo;

    [ObservableProperty]
    private string? _repoBanner;

    [ObservableProperty]
    private string _repoName = "";

    [ObservableProperty]
    private string _baseChipText = "";

    [ObservableProperty]
    private bool _baseChipWarn;

    /// <summary>The selected worktree as a row, for the detail header.</summary>
    [ObservableProperty]
    private WorktreeRowVM? _selectedRow;

    private string _view;

    /// <summary>The view of the repository: "worktrees", "graph" or "activity".</summary>
    public string View
    {
        get => _view;
        set
        {
            if (_view == value)
                return;

            _view = value;
            _prefs.View = value;
            _store.Save(_prefs);
            NotifyViews();
            if (!_refreshing)
                Refresh();
        }
    }

    /// <summary>The worktree list and details are shown.</summary>
    public bool IsWorktreesView => _view == "worktrees";

    /// <summary>The graph is shown.</summary>
    public bool IsGraphView => _view == "graph";

    /// <summary>The activity is shown.</summary>
    public bool IsActivityView => _view == "activity";

    /// <summary>The graph is shown; the former name of <see cref="IsGraphView"/>.</summary>
    public bool IsTopologyTab => IsGraphView;

    private void NotifyViews()
    {
        OnPropertyChanged(nameof(View));
        OnPropertyChanged(nameof(IsWorktreesView));
        OnPropertyChanged(nameof(IsGraphView));
        OnPropertyChanged(nameof(IsActivityView));
        OnPropertyChanged(nameof(IsTopologyTab));
    }

    /// <summary>Chooses the view.</summary>
    [RelayCommand]
    private void SetView(string view) => View = view;

    [ObservableProperty]
    private string? _rulerMessage;

    [ObservableProperty]
    private string? _rulerUnrelatedMessage;

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            if (CurrentRepo is null && _repos.Count > 0)
            {
                _repoId = _repos[0].Id;
                _worktreeId = _path = null;
            }

            var repo = CurrentRepo;
            if (repo is not null && CurrentWorktree is null)
            {
                // Back to the last choice, or the first worktree if there is none or it no longer exists
                var chosen = _prefs.Worktrees.GetValueOrDefault(repo.Id);
                _worktreeId = (repo.Worktrees.FirstOrDefault(w => w.Id == chosen) ?? repo.Worktrees.FirstOrDefault())?.Id;
                _path = null;
            }

            _clocks.Clear();
            RenderRepositories();
            HasRepos = _repos.Count > 0;
            HasRepo = repo is not null;
            LoadTimeline();
            if (repo is null)
            {
                WorktreeRows.Clear();
                AttentionItems.Clear();
                RulerRows.Clear();
                RulerUnrelated.Clear();
                FileRows.Clear();
                DiffRows.Clear();
                SplitRows.Clear();
                SelectedRow = null;
                RepoBanner = null;
                RepoName = "";
                HasAttention = false;
                RebuildTimelineRows();
                return;
            }

            RepoName = repo.Name;
            RepoBanner = repo.Error is null ? null : _l.Format(repo.Error);
            RenderRepoForms(repo);
            RenderAttention(repo);
            SelectedRow = CurrentWorktree is { } selected ? BuildRow(repo, selected) : null;
            if (IsGraphView)
            {
                WorktreeRows.Clear();
                RenderRuler(repo);
            }
            else
            {
                RulerRows.Clear();
                RulerUnrelated.Clear();
                RulerMessage = RulerUnrelatedMessage = null;
                RenderRows(repo);
            }

            RenderFiles(repo);
            RebuildTimelineRows();
        }
        finally
        {
            _refreshing = false;
            StateChanged?.Invoke();
        }

        _ = UpdateDiffAsync();
    }

    private void RenderRepositories()
    {
        Repos.Clear();
        foreach (var repo in _repos)
        {
            var id = repo.Id;
            var region = Fmt.RegionOverlaps(repo.Overlaps);
            Repos.Add(new RepoItem
            {
                Id = id,
                Name = repo.Name,
                Path = repo.Path,
                IsActive = repo.Worktrees.Any(w => w.IsActive),
                IsSelected = id == _repoId,
                OverlapText = repo.Overlaps.Count > 0 ? $"⚠ {repo.Overlaps.Count}" : null,
                OverlapBad = region > 0,
                OverlapTip = region > 0 ? _l.T("ui.overlapCountRegion", ("count", region)) : _l.T("ui.overlapCount"),
                ErrorText = repo.Error is null ? null : _l.T("ui.error"),
                ErrorTip = repo.Error is null ? null : _l.Format(repo.Error),
                Select = new RelayCommand(() => SelectRepo(id)),
            });
        }
    }

    // ---- Worktree list

    [ObservableProperty]
    private string _worktreeQuery = "";

    [ObservableProperty]
    private string _quickFilter = "all";

    [ObservableProperty]
    private string? _worktreeListMessage;

    partial void OnWorktreeQueryChanged(string value) => RefreshIfIdle();

    partial void OnQuickFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsFilterAll));
        OnPropertyChanged(nameof(IsFilterChanged));
        OnPropertyChanged(nameof(IsFilterOverlap));
        RefreshIfIdle();
    }

    /// <summary>All worktrees are listed.</summary>
    public bool IsFilterAll => QuickFilter == "all";

    /// <summary>Only worktrees with changes are listed.</summary>
    public bool IsFilterChanged => QuickFilter == "changed";

    /// <summary>Only worktrees with overlaps are listed.</summary>
    public bool IsFilterOverlap => QuickFilter == "overlap";

    /// <summary>Chooses the quick filter of the worktree list: "all", "changed" or "overlap".</summary>
    [RelayCommand]
    private void SetQuickFilter(string filter) => QuickFilter = filter;

    private void RefreshIfIdle()
    {
        if (!_refreshing)
            Refresh();
    }

    private void RenderRows(RepositorySnapshot repo)
    {
        var query = WorktreeQuery.Trim();
        var rows = new List<(WorktreeSnapshot Worktree, WorktreeRowVM Row)>();
        foreach (var w in repo.Worktrees)
        {
            var row = BuildRow(repo, w);
            if (query.Length > 0
                && !new[] { row.Label, w.Name, w.Path }.Any(t => t.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            {
                continue;
            }

            if ((QuickFilter == "changed" && row.FileCount == 0) || (QuickFilter == "overlap" && row.OverlapText is null))
                continue;

            rows.Add((w, row));
        }

        // The main worktree first, then the ones that changed recently; the rest keeps its order
        var sorted = rows
            .Select((r, i) => (r.Row, Index: i, r.Worktree))
            .OrderByDescending(r => r.Worktree.IsMain)
            .ThenByDescending(r => r.Worktree.IsActive)
            .ThenBy(r => r.Index)
            .Select(r => r.Row)
            .ToList();

        WorktreeRows.Clear();
        foreach (var row in sorted)
            WorktreeRows.Add(row);

        WorktreeListMessage = sorted.Count == 0 ? _l.T(repo.Worktrees.Count == 0 ? "ui.noWorktrees" : "desktop.noMatch") : null;
    }

    private WorktreeRowVM BuildRow(RepositorySnapshot repo, WorktreeSnapshot w)
    {
        var id = w.Id;
        var files = HideUnchangedFiles(w.Uncommitted);
        var mine = repo.Overlaps.Where(o => o.WorktreeIds.Contains(id)).ToList();
        var sameLines = Fmt.RegionOverlaps(mine, id);
        var baseBranch = Fmt.BaseOf(repo, w);
        var errors = new List<string>();
        if (w.IsMissing)
            errors.Add(_l.T("ui.missing"));
        if (w.Error is not null)
            errors.Add(_l.Format(w.Error));

        var broken = w.IsMissing || w.Error is not null;
        var hasBase = !broken && baseBranch is not null && w.Ahead is not null;
        string? remote = null;
        string? remoteTip = null;
        var remoteWarn = false;
        if (!broken && w.Remote is { } r)
        {
            remoteWarn = r.Behind > 0;
            remote = r.Behind > 0 ? $"⇣ {r.Behind}" : null;
            remoteTip = _l.T("ui.remoteSync", ("upstream", r.Upstream), ("ahead", r.Ahead), ("behind", r.Behind)) + "\n" + _l.T("ui.remoteHint");
        }

        TimeAgo? time = null;
        if (!broken)
        {
            time = new TimeAgo(w.LastActivity);
            _clocks.Add(time);
        }

        return new WorktreeRowVM
        {
            Id = id,
            Path = w.Path,
            Label = Fmt.Label(_l, w),
            SubTitle = $"{w.Name} · {(Fmt.Short(w.HeadSha) is { Length: > 0 } sha ? sha : _l.T("ui.noCommitYet"))}",
            IsActive = w.IsActive,
            IsMain = w.IsMain,
            MainBadge = w.IsMain ? _l.T("ui.mainWorktree") : null,
            IsSelected = id == _worktreeId,
            IsBroken = broken,
            FileCount = broken ? 0 : files.Count,
            Added = !broken && files.Count > 0 ? $"+{files.Sum(f => f.Added)}" : null,
            Removed = !broken && files.Count > 0 ? $"−{files.Sum(f => f.Removed)}" : null,
            Ahead = hasBase && w.Ahead > 0 ? $"↑{w.Ahead}" : null,
            Behind = hasBase && w.Behind > 0 ? $"↓{w.Behind}" : null,
            AheadTip = hasBase
                ? _l.T("ui.sinceBase", ("base", baseBranch), ("ahead", w.Ahead), ("behind", w.Behind), ("count", HideUnchangedFiles(w.SinceBase).Count))
                : null,
            OverlapText = mine.Count > 0 ? $"⚠ {mine.Count}" : null,
            OverlapBad = sameLines > 0,
            OverlapTip = mine.Count == 0 ? null
                : _l.T("ui.overlappingFiles", ("count", mine.Count)) + (sameLines > 0 ? " " + _l.T("ui.overlappingLines", ("count", sameLines)) : ""),
            OwnBase = w.BaseOverride is null ? null : _l.T("ui.ownBase", ("base", w.BaseOverride)),
            OwnBaseBad = w.BaseOverride is not null && w.BaseOverride != w.BaseBranch,
            OwnBaseTip = w.BaseOverride is null ? null
                : w.BaseOverride == w.BaseBranch ? _l.T("ui.ownBaseHint")
                : _l.T("ui.ownBaseMissing", ("name", w.BaseOverride), ("base", repo.BaseBranch)),
            Cleanup = w.Cleanup is null ? null : CleanupLabel(repo, w),
            CleanupTip = _l.T("ui.cleanup.hint"),
            Remote = remote,
            RemoteWarn = remoteWarn,
            RemoteTip = remoteTip,
            Errors = errors,
            Time = time,
            Select = new RelayCommand(() => SelectWorktree(id)),
        };
    }

    // ---- Overlap bar

    [ObservableProperty]
    private bool _hasAttention;

    [ObservableProperty]
    private string _attentionTitle = "";

    [ObservableProperty]
    private bool _attentionOpen = true;

    /// <summary>Shows or hides the list of the overlap bar.</summary>
    [RelayCommand]
    private void ToggleAttention() => AttentionOpen = !AttentionOpen;

    private void RenderAttention(RepositorySnapshot repo)
    {
        AttentionItems.Clear();
        // Lines that touch come first, files that were not compared line by line last
        foreach (var overlap in repo.Overlaps.OrderByDescending(o => o.Level).ThenBy(o => o.Path, StringComparer.Ordinal))
        {
            var o = overlap;
            var names = repo.Worktrees.Where(w => o.WorktreeIds.Contains(w.Id)).Select(w => Fmt.Label(_l, w));
            AttentionItems.Add(new AttentionVM
            {
                Path = o.Path,
                Names = string.Join(_l.T("list.separator"), names),
                Level = o.Level,
                LevelText = _l.T(o.Level switch
                {
                    OverlapLevel.SameRegion => "ui.attention.sameLines",
                    OverlapLevel.SameFile => "ui.attention.sameFile",
                    _ => "ui.attention.unknown",
                }),
                Open = new RelayCommand(() => OpenOverlap(o)),
            });
        }

        HasAttention = AttentionItems.Count > 0;
        AttentionTitle = _l.T("ui.attention.title", ("count", AttentionItems.Count));
    }

    private void OpenOverlap(Overlap overlap)
    {
        if (CurrentRepo is not { } repo)
            return;

        // Prefer the worktree that is already selected
        var id = overlap.WorktreeIds.Contains(_worktreeId ?? "") ? _worktreeId : overlap.WorktreeIds.FirstOrDefault(i => repo.Worktrees.Any(w => w.Id == i));
        if (id is not null)
            OpenFile(id, overlap.Path);
    }

    private string CleanupLabel(RepositorySnapshot repo, WorktreeSnapshot w) =>
        _l.T(w.Cleanup == CleanupHint.Missing ? "ui.cleanup.missing" : "ui.cleanup.merged", ("base", Fmt.BaseOf(repo, w)));

    private void RenderRuler(RepositorySnapshot repo)
    {
        var view = _rulerBuilder.Build(repo, _worktreeId, id => OpenFile(id, null));
        RulerRows.Clear();
        foreach (var row in view.Rows)
            RulerRows.Add(row);

        RulerUnrelated.Clear();
        foreach (var chip in view.Unrelated)
            RulerUnrelated.Add(chip);

        RulerMessage = view.Message;
        RulerUnrelatedMessage = view.UnrelatedMessage;
    }

    private List<FileChange> HideUnchangedFiles(IEnumerable<FileChange> files) =>
        HideUnchanged ? files.Where(f => !Fmt.IsContentUnchanged(f)).ToList() : files.ToList();

    private List<FileChange> VisibleFiles(IEnumerable<FileChange> files)
    {
        var query = FileQuery.Trim();
        var shown = HideUnchangedFiles(files);
        return query.Length == 0
            ? shown
            : shown.Where(f => f.Path.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || f.OldPath?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true).ToList();
    }

    [ObservableProperty]
    private string _fileQuery = "";

    partial void OnFileQueryChanged(string value) => RefreshIfIdle();

    // ---- Files

    [ObservableProperty]
    private bool _hideUnchanged;

    [ObservableProperty]
    private bool _treeView;

    partial void OnHideUnchangedChanged(bool value)
    {
        _prefs.HideUnchanged = value;
        _store.Save(_prefs);
        if (!_refreshing)
            Refresh();
    }

    partial void OnTreeViewChanged(bool value)
    {
        _prefs.TreeView = value;
        _store.Save(_prefs);
        if (!_refreshing)
            Refresh();
    }

    [ObservableProperty]
    private string _filesTitle = "";

    [ObservableProperty]
    private bool _hasWorktree;

    [ObservableProperty]
    private bool _hasBaseScope;

    [ObservableProperty]
    private string _baseScopeText = "";

    [ObservableProperty]
    private bool _isBaseScope;

    /// <summary>The uncommitted scope is selected.</summary>
    public bool IsUncommittedScope => !IsBaseScope;

    [ObservableProperty]
    private string? _cleanupText;

    [ObservableProperty]
    private string? _filesMessage;

    [ObservableProperty]
    private string? _omittedText;

    /// <summary>"(3 hidden)" after the hide option.</summary>
    [ObservableProperty]
    private string _hiddenText = "";

    /// <summary>Selects the scope of the diff.</summary>
    [RelayCommand]
    private void SelectScope(string scope)
    {
        _baseScope = scope == "base";
        _collapsedDirs.Clear();
        Refresh();
    }

    /// <summary>Copies the commands that remove the selected worktree.</summary>
    [RelayCommand]
    private async Task CopyCleanup()
    {
        if (CurrentRepo is not { } repo || CurrentWorktree is not { } worktree)
            return;

        var commands = Fmt.CleanupCommands(repo, worktree);
        if (commands.Count == 0)
        {
            Toast(_l.T("desktop.cleanupUnsafe"), worktree.Path, () => { });
            return;
        }

        try
        {
            await CopyText(string.Join('\n', commands));
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or IOException)
        {
            Toast(_l.T("desktop.openFailed"), e.Message, () => { });
            return;
        }

        _copied = true;
        OnPropertyChanged(nameof(CopyCleanupText));
        await Task.Delay(1500);
        _copied = false;
        OnPropertyChanged(nameof(CopyCleanupText));
    }

    /// <summary>Text of the copy button.</summary>
    public string CopyCleanupText => _l.T(_copied ? "ui.cleanup.copied" : "ui.cleanup.copy");

    private void RenderFiles(RepositorySnapshot repo)
    {
        FileRows.Clear();
        var worktree = CurrentWorktree;
        HasWorktree = worktree is not null;
        if (worktree is null)
        {
            FilesMessage = _l.T("ui.selectWorktree");
            return;
        }

        var baseBranch = Fmt.BaseOf(repo, worktree);
        HasBaseScope = baseBranch is not null && worktree.Ahead is not null;
        BaseScopeText = _l.T("ui.relativeToBase", ("base", baseBranch));
        var scope = CurrentScope;
        IsBaseScope = scope == DiffScope.Base;
        OnPropertyChanged(nameof(IsUncommittedScope));
        FilesTitle = Fmt.Label(_l, worktree);
        CleanupText = worktree.Cleanup is null ? null : CleanupLabel(repo, worktree);

        var all = scope == DiffScope.Base ? worktree.SinceBase : worktree.Uncommitted;
        var files = VisibleFiles(all);
        var hidden = all.Count - HideUnchangedFiles(all).Count;
        HiddenText = hidden > 0 ? $" ({_l.T("ui.hiddenCount", ("count", hidden))})" : "";
        FilesMessage = files.Count == 0 ? _l.T(FileQuery.Trim().Length > 0 && all.Count > 0 ? "desktop.noMatch" : "ui.noChanges") : null;
        OmittedText = worktree.OmittedFiles > 0 ? _l.T("ui.tooManyFiles", ("count", worktree.OmittedFiles)) : null;

        FileRowVM Row(FileChange file, bool inTree, double indent)
        {
            var overlap = repo.Overlaps.FirstOrDefault(o => o.Path == file.Path && o.WorktreeIds.Contains(worktree.Id));
            string? text = null;
            var warn = false;
            if (overlap is not null)
            {
                var others = Fmt.OthersIn(overlap, worktree.Id)
                    .Select(id => repo.Worktrees.FirstOrDefault(w => w.Id == id))
                    .OfType<WorktreeSnapshot>()
                    .Select(w => Fmt.Label(_l, w))
                    .ToList();
                if (others.Count > 0)
                {
                    var level = Fmt.LevelFor(overlap, worktree.Id);
                    warn = level != OverlapLevel.SameFile;
                    text = _l.T(level == OverlapLevel.SameRegion ? "ui.sameLinesAs" : "ui.alsoModifiedBy", ("names", string.Join(_l.T("list.separator"), others)));
                }
            }

            var path = file.Path;
            return new FileRowVM
            {
                Indent = indent,
                Name = file.OldPath is not null ? $"{file.OldPath} → {file.Path}" : inTree ? file.Path.Split('/')[^1] : file.Path,
                Path = path,
                Kind = _l.T(Fmt.KindKey(file.Kind)),
                KindClass = file.Kind.ToString(),
                Plus = file.IsBinary ? null : $"+{file.Added}",
                Minus = file.IsBinary ? null : $"−{file.Removed}",
                BinaryText = file.IsBinary ? _l.T("ui.binary") : null,
                Overlap = text,
                OverlapWarn = warn,
                IsSelected = path == _path,
                Activate = new RelayCommand(() => SelectFile(path)),
            };
        }

        if (!TreeView)
        {
            foreach (var file in files)
                FileRows.Add(Row(file, false, 0));
            return;
        }

        void AddTree(TreeNode node, int depth)
        {
            var byName = StringComparer.CurrentCultureIgnoreCase;
            foreach (var dir in node.Dirs.Values.OrderBy(d => d.Name, byName))
            {
                var key = dir.Key ?? dir.Path;
                var collapsed = _collapsedDirs.Contains(key);
                FileRows.Add(new FileRowVM
                {
                    IsDir = true,
                    Indent = depth * 14,
                    Caret = collapsed ? "▸" : "▾",
                    Name = dir.Name,
                    Path = dir.Path,
                    Count = dir.Count.ToString(CultureInfo.InvariantCulture),
                    // A collapsed folder hides the selected file, so mark the folder instead
                    HoldsSelection = collapsed && _path?.StartsWith(dir.Path + "/", StringComparison.Ordinal) == true,
                    Activate = new RelayCommand(() =>
                    {
                        if (!_collapsedDirs.Remove(key))
                            _collapsedDirs.Add(key);
                        Refresh();
                    }),
                });
                if (!collapsed)
                    AddTree(dir, depth + 1);
            }

            foreach (var file in node.Files.OrderBy(f => f.Path.Split('/')[^1], byName))
                FileRows.Add(Row(file, true, depth * 14));
        }

        AddTree(FileTree.Build(files), 0);
    }

    // ---- Worktree actions

    /// <summary>Shows a folder in the file manager; set by tests to avoid starting programs.</summary>
    public Func<string, bool> RevealFolder { get; set; } = SystemShell.Reveal;

    /// <summary>Opens a terminal in a folder; set by tests to avoid starting programs.</summary>
    public Func<string, bool> OpenTerminalIn { get; set; } = SystemShell.OpenTerminal;

    /// <summary>Copies the path of the selected worktree.</summary>
    [RelayCommand]
    private async Task CopyPath()
    {
        if (CurrentWorktree is not { } worktree)
            return;

        try
        {
            await CopyText(worktree.Path);
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or IOException)
        {
            Toast(_l.T("desktop.openFailed"), e.Message, () => { });
        }
    }

    /// <summary>Shows the selected worktree in the file manager.</summary>
    [RelayCommand]
    private void RevealWorktree() => OpenExternally(RevealFolder);

    /// <summary>Opens a terminal in the selected worktree.</summary>
    [RelayCommand]
    private void OpenWorktreeTerminal() => OpenExternally(OpenTerminalIn);

    private void OpenExternally(Func<string, bool> open)
    {
        if (CurrentWorktree is not { } worktree)
            return;

        if (!open(worktree.Path))
            Toast(_l.T("desktop.openFailed"), worktree.Path, () => { });
    }

    // ---- Diff

    [ObservableProperty]
    private string? _diffMessage;

    [ObservableProperty]
    private string? _diffHeader;

    [ObservableProperty]
    private string? _diffNote;

    [ObservableProperty]
    private string? _diffTruncated;

    private async Task UpdateDiffAsync()
    {
        var repo = CurrentRepo;
        var worktree = CurrentWorktree;
        var scope = CurrentScope;
        var file = worktree is null ? null : (scope == DiffScope.Base ? worktree.SinceBase : worktree.Uncommitted).FirstOrDefault(f => f.Path == _path);
        if (repo is null || worktree is null || file is null)
        {
            _diffKey = _diffTarget = null;
            _diffVersion++;
            ShowDiffMessage(_l.T(_path is not null ? "ui.fileGone" : "ui.selectFile"));
            return;
        }

        // Request again only when the file content, scope or base changed
        var target = string.Join('\n', worktree.Id, scope, file.Path);
        var key = string.Join('\n', target, file.Fingerprint, Fmt.BaseOf(repo, worktree), worktree.HeadSha);
        if (key == _diffKey)
            return;

        _diffKey = key;
        var version = ++_diffVersion;
        if (_diffTarget != target)
        {
            _diffTarget = target;
            ShowDiffMessage(_l.T("ui.loading"));
        }

        try
        {
            var diff = await _monitor.GetDiffAsync(worktree.Id, file.Path, scope);
            if (version != _diffVersion)
                return;

            if (diff is null)
            {
                _diffKey = null;
                ShowDiffMessage(_l.T("ui.fileGone"));
                return;
            }

            ShowDiff(diff);
        }
        catch (Exception e) when (e is MonitorException or IOException or InvalidOperationException)
        {
            if (version != _diffVersion)
                return;

            _diffKey = null;
            ShowDiffMessage(ErrorText(e));
        }
    }

    private List<DiffRowVM> _unifiedRows = [];

    [ObservableProperty]
    private bool _diffSplit;

    /// <summary>The diff is shown in one column.</summary>
    public bool IsDiffUnified => !DiffSplit;

    partial void OnDiffSplitChanged(bool value)
    {
        _prefs.DiffSplit = value;
        _store.Save(_prefs);
        OnPropertyChanged(nameof(IsDiffUnified));
        FillSplitRows();
    }

    /// <summary>Chooses the diff layout: "split" or "unified".</summary>
    [RelayCommand]
    private void SetDiffMode(string mode) => DiffSplit = mode == "split";

    private void FillSplitRows()
    {
        SplitRows.Clear();
        if (!DiffSplit)
            return;

        foreach (var row in SplitDiff.Build(_unifiedRows))
            SplitRows.Add(row);
    }

    private void ShowDiffMessage(string message)
    {
        _unifiedRows = [];
        SplitRows.Clear();
        DiffRows.Clear();
        DiffHeader = DiffNote = DiffTruncated = null;
        DiffMessage = message;
    }

    private void ShowDiff(FileDiff diff)
    {
        var rows = new List<DiffRowVM>();
        foreach (var hunk in diff.Hunks)
        {
            rows.Add(new DiffRowVM("hunk", "", "", "", hunk.Header));
            foreach (var line in hunk.Lines)
            {
                rows.Add(new DiffRowVM(
                    line.Kind.ToString().ToLowerInvariant(), line.OldNumber?.ToString(CultureInfo.InvariantCulture) ?? "",
                    line.NewNumber?.ToString(CultureInfo.InvariantCulture) ?? "",
                    line.Kind switch { DiffLineKind.Added => "+", DiffLineKind.Removed => "-", _ => " " }, line.Text));
            }
        }

        DiffMessage = null;
        DiffHeader = diff.Path;
        DiffNote = diff.IsBinary ? _l.T("ui.binaryDiff") : rows.Count == 0 ? _l.T("ui.emptyDiff") : null;
        DiffTruncated = diff.IsTruncated ? _l.T("ui.truncatedDiff") : null;
        DiffRows.Clear();
        foreach (var row in rows)
            DiffRows.Add(row);

        _unifiedRows = rows;
        FillSplitRows();
    }

    // ---- Timeline

    [ObservableProperty]
    private string _timelineQuery = "";

    [ObservableProperty]
    private bool _groupFiles;

    [ObservableProperty]
    private bool _groupCommits;

    [ObservableProperty]
    private bool _groupStructure;

    [ObservableProperty]
    private OptionItem? _selectedTimelineWorktree;

    partial void OnTimelineQueryChanged(string value) => RebuildTimelineRows();

    partial void OnGroupFilesChanged(bool value) => GroupsChanged();

    partial void OnGroupCommitsChanged(bool value) => GroupsChanged();

    partial void OnGroupStructureChanged(bool value) => GroupsChanged();

    partial void OnSelectedTimelineWorktreeChanged(OptionItem? value)
    {
        if (_refreshing || value is null)
            return;

        _timelineWorktreeId = value.Id;
        RebuildTimelineRows();
    }

    private HashSet<string> Groups()
    {
        var groups = new HashSet<string>();
        if (GroupFiles)
            groups.Add("files");
        if (GroupCommits)
            groups.Add("commits");
        if (GroupStructure)
            groups.Add("structure");
        return groups;
    }

    private void GroupsChanged()
    {
        _prefs.TimelineGroups = [.. Groups()];
        _store.Save(_prefs);
        RebuildTimelineRows();
    }

    // Reads the entries of the shown repository again without touching the filters
    private void ReloadTimeline()
    {
        if (_timelineRepo is null || _timelineRepo != _repoId || CurrentRepo is null)
        {
            _timelineRepo = null;
            return;
        }

        MergeTimeline(_monitor.GetTimeline(_timelineRepo, _timelineLimit));
        ShowTimelineTools();
    }

    private void LoadTimeline()
    {
        if (_timelineRepo == _repoId)
            return;

        _timelineRepo = _repoId;
        _timeline = [];
        _timelineLimit = TimelineLogic.Page;
        _timelineWorktreeId = "";
        TimelineQuery = "";
        if (_repoId is null || CurrentRepo is null)
            return;

        MergeTimeline(_monitor.GetTimeline(_repoId, _timelineLimit));
        ShowTimelineTools();
    }

    private void MergeTimeline(IEnumerable<ActivityEntry> entries)
    {
        var byId = _timeline.ToDictionary(e => e.Id);
        foreach (var entry in entries)
        {
            if (!byId.TryGetValue(entry.Id, out var old) || entry.Time >= old.Time)
                byId[entry.Id] = entry;
        }

        _timeline = byId.Values.OrderByDescending(e => e.Time).Take(_timelineLimit).ToList();
    }

    private string EntryLabel(ActivityEntry entry) =>
        CurrentRepo?.Worktrees.FirstOrDefault(w => w.Id == entry.WorktreeId) is { } w ? Fmt.Label(_l, w) : entry.WorktreeName;

    // The choice of worktree lists the ones with entries
    private void ShowTimelineTools()
    {
        var labels = new Dictionary<string, string>();
        foreach (var entry in _timeline)
            labels.TryAdd(entry.WorktreeId, EntryLabel(entry));

        // A worktree that has no entry any more cannot stay chosen
        if (_timelineWorktreeId.Length > 0 && !labels.ContainsKey(_timelineWorktreeId))
            _timelineWorktreeId = "";

        var wasRefreshing = _refreshing;
        _refreshing = true;
        TimelineWorktrees.Clear();
        TimelineWorktrees.Add(new OptionItem("", _l.T("ui.allWorktrees")));
        foreach (var (id, label) in labels)
            TimelineWorktrees.Add(new OptionItem(id, label));
        SelectedTimelineWorktree = TimelineWorktrees.First(o => o.Id == _timelineWorktreeId);
        _refreshing = wasRefreshing;
    }

    private void RebuildTimelineRows()
    {
        TimelineRows.Clear();
        if (_timeline.Count == 0)
        {
            TimelineRows.Add(new TimelineRowVM { IsMessage = true, Text = _l.T("ui.noTimeline") });
            return;
        }

        var shown = TimelineLogic.Filter(_timeline, _timelineWorktreeId, Groups(), TimelineQuery);
        if (shown.Count == 0)
            TimelineRows.Add(new TimelineRowVM { IsMessage = true, Text = _l.T("ui.timelineNoMatch") });

        foreach (var group in TimelineLogic.GroupByDay(shown, DateTimeOffset.Now))
        {
            TimelineRows.Add(new TimelineRowVM
            {
                IsDay = true,
                Text = group.When == "date" ? group.Time.ToLocalTime().ToString("D", _l.Culture) : _l.T("ui." + group.When),
            });
            foreach (var entry in group.Entries)
            {
                var local = entry.Time.ToLocalTime();
                var e = entry;
                TimelineRows.Add(new TimelineRowVM
                {
                    Time = local.ToString("HH:mm:ss", _l.Culture),
                    TimeTip = local.ToString("G", _l.Culture),
                    Worktree = EntryLabel(entry),
                    Kind = _l.T(Fmt.ActivityKey(entry.Kind)),
                    KindClass = entry.Kind.ToString(),
                    Path = entry.Path ?? "",
                    Detail = entry.Text is not null ? _l.Format(entry.Text) : entry.Detail,
                    Activate = new RelayCommand(() => OpenEntry(e)),
                });
            }
        }

        // Entries beyond the ones loaded may still match, so offer to fetch more even when nothing matches yet
        if (TimelineLogic.NextLimit(_timelineLimit) is not null && _timeline.Count >= _timelineLimit)
            TimelineRows.Add(new TimelineRowVM { IsMore = true, Text = _l.T("ui.timelineMore"), Activate = new RelayCommand(LoadMoreTimeline) });
    }

    private void LoadMoreTimeline()
    {
        if (TimelineLogic.NextLimit(_timelineLimit) is not { } limit || _repoId is null)
            return;

        _timelineLimit = limit;
        MergeTimeline(_monitor.GetTimeline(_repoId, limit));
        ShowTimelineTools();
        RebuildTimelineRows();
    }

    // ---- Forms

    // Saving the configuration can fail on the disk; that is shown like any other refusal instead of ending the program
    private static bool IsExpected(Exception e) => e is MonitorException or IOException or UnauthorizedAccessException;

    private string ErrorText(Exception error) => error is MonitorException m ? _l.Format(m.Text) : error.Message;

    private string? ErrorOf(Exception? error) => error is null ? null : ErrorText(error);

    /// <summary>Error of the add form.</summary>
    public string? AddError => ErrorOf(_addError);

    /// <summary>Error of the repository form.</summary>
    public string? RepoError => ErrorOf(_repoError);

    /// <summary>Error of the worktree base form.</summary>
    public string? WorktreeBaseError => ErrorOf(_worktreeBaseError);

    /// <summary>Error of the settings.</summary>
    public string? SettingsError => ErrorOf(_settingsError);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddButtonText))]
    [NotifyCanExecuteChangedFor(nameof(AddRepositoryCommand))]
    private bool _addBusy;

    [ObservableProperty]
    private string _addPath = "";

    /// <summary>Text of the add button.</summary>
    public string AddButtonText => _l.T(AddBusy ? "ui.adding" : "ui.add");

    /// <summary>Adds the repository whose path was typed.</summary>
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddRepository()
    {
        AddBusy = true;
        _addError = null;
        OnPropertyChanged(nameof(AddError));
        try
        {
            if (string.IsNullOrWhiteSpace(AddPath))
                throw new MonitorException(UiText.Of(TextCodes.RepoPathRequired));

            var repo = await _monitor.AddRepositoryAsync(AddPath.Trim());
            AddPath = "";
            Upsert(repo);
            SelectRepo(repo.Id);
            RepositoryAdded?.Invoke();
        }
        catch (Exception e) when (IsExpected(e))
        {
            _addError = e;
            OnPropertyChanged(nameof(AddError));
        }
        finally
        {
            AddBusy = false;
        }
    }

    private bool CanAdd() => !AddBusy;

    /// <summary>Opens the dialog that adds a repository.</summary>
    [RelayCommand]
    private void OpenAddRepository()
    {
        _addError = null;
        OnPropertyChanged(nameof(AddError));
        ShowAddDialog();
    }

    /// <summary>Adds the repositories of the folders that were dropped on the window; a failure is shown as a message.</summary>
    /// <param name="paths">Folders.</param>
    public async Task AddDroppedAsync(IEnumerable<string> paths)
    {
        foreach (var path in paths.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct())
        {
            try
            {
                var repo = await _monitor.AddRepositoryAsync(path);
                Upsert(repo);
                SelectRepo(repo.Id);
            }
            catch (Exception e) when (IsExpected(e))
            {
                Toast(_l.T("ui.addRepository"), $"{path}\n{ErrorText(e)}", () => { });
            }
        }
    }

    [ObservableProperty]
    private string _baseBranchText = "";

    [ObservableProperty]
    private string? _baseRemoteText;

    [ObservableProperty]
    private bool _baseRemoteWarn;

    [ObservableProperty]
    private bool _muteRepo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ApplyButtonText))]
    private bool _repoBusy;

    /// <summary>Text of the apply buttons.</summary>
    public string ApplyButtonText => _l.T(RepoBusy ? "ui.applying" : "ui.apply");

    partial void OnMuteRepoChanged(bool value)
    {
        if (_refreshing || _repoId is null)
            return;

        if (value)
        {
            if (!_prefs.MutedRepos.Contains(_repoId))
                _prefs.MutedRepos.Add(_repoId);
        }
        else
        {
            _prefs.MutedRepos.Remove(_repoId);
        }

        _store.Save(_prefs);
    }

    [ObservableProperty]
    private bool _showWorktreeBase;

    [ObservableProperty]
    private string _worktreeBaseText = "";

    [ObservableProperty]
    private string _worktreeBasePlaceholder = "";

    [ObservableProperty]
    private string? _worktreeBaseNote;

    private void RenderRepoForms(RepositorySnapshot repo)
    {
        var shownBase = repo.Id + "|" + repo.BaseBranch;
        if (_baseShownFor != shownBase)
        {
            _baseShownFor = shownBase;
            BaseBranchText = repo.BaseBranch ?? "";
        }

        BaseRemoteText = repo.BaseRemote is { } remote && repo.BaseBranch is not null
            ? _l.T(remote.Behind > 0 ? "ui.baseRemoteStale" : "ui.baseRemote",
                ("upstream", remote.Upstream), ("ahead", remote.Ahead), ("behind", remote.Behind), ("base", repo.BaseBranch))
            : null;
        BaseRemoteWarn = repo.BaseRemote?.Behind > 0;
        BaseChipText = repo.BaseBranch ?? _l.T("desktop.baseNone");
        BaseChipWarn = repo.BaseBranch is null || BaseRemoteWarn;
        MuteRepo = _prefs.MutedRepos.Contains(repo.Id);

        var worktree = CurrentWorktree;
        ShowWorktreeBase = worktree is not null && repo.BaseBranch is not null;
        if (!ShowWorktreeBase)
            return;

        WorktreeBasePlaceholder = _l.T("ui.worktreeBasePlaceholder", ("base", repo.BaseBranch));
        var shown = worktree!.Id + "|" + worktree.BaseOverride;
        if (_worktreeBaseShownFor != shown)
        {
            _worktreeBaseShownFor = shown;
            WorktreeBaseText = worktree.BaseOverride ?? "";
        }

        WorktreeBaseNote = worktree.BaseOverride is not null && worktree.BaseOverride != worktree.BaseBranch
            ? _l.T("ui.ownBaseMissing", ("name", worktree.BaseOverride), ("base", repo.BaseBranch))
            : null;
    }

    /// <summary>Sets the base branch of the repository.</summary>
    [RelayCommand]
    private async Task ApplyBase()
    {
        if (_repoId is null || RepoBusy)
            return;

        RepoBusy = true;
        _repoError = null;
        OnPropertyChanged(nameof(RepoError));
        try
        {
            var text = BaseBranchText.Trim();
            if (await _monitor.SetBaseBranchAsync(_repoId, text.Length > 0 ? text : null) is { } repo)
            {
                Upsert(repo);
                _baseShownFor = null;
                ReloadTimeline();
                Refresh();
            }
        }
        catch (Exception e) when (IsExpected(e))
        {
            _repoError = e;
            OnPropertyChanged(nameof(RepoError));
        }
        finally
        {
            RepoBusy = false;
        }
    }

    /// <summary>Sets the base branch of the selected worktree.</summary>
    [RelayCommand]
    private async Task ApplyWorktreeBase()
    {
        if (_worktreeId is null || RepoBusy)
            return;

        RepoBusy = true;
        _worktreeBaseError = null;
        OnPropertyChanged(nameof(WorktreeBaseError));
        try
        {
            var text = WorktreeBaseText.Trim();
            if (await _monitor.SetWorktreeBaseAsync(_worktreeId, text.Length > 0 ? text : null) is { } repo)
            {
                Upsert(repo);
                _worktreeBaseShownFor = null;
                _diffKey = null;
                Refresh();
            }
        }
        catch (Exception e) when (IsExpected(e))
        {
            _worktreeBaseError = e;
            OnPropertyChanged(nameof(WorktreeBaseError));
        }
        finally
        {
            RepoBusy = false;
        }
    }

    /// <summary>Stops monitoring the selected repository after asking.</summary>
    [RelayCommand]
    private async Task RemoveRepository()
    {
        if (CurrentRepo is not { } repo || !await Confirm(_l.T("ui.confirmRemove", ("name", repo.Name))))
            return;

        _repoError = null;
        try
        {
            await _monitor.RemoveRepositoryAsync(repo.Id);
        }
        catch (Exception e) when (IsExpected(e))
        {
            _repoError = e;
        }

        OnPropertyChanged(nameof(RepoError));
    }

    // ---- Settings

    [ObservableProperty]
    private string _idleMinutes = "";

    [ObservableProperty]
    private string _pollSeconds = "";

    [ObservableProperty]
    private string _activeMinutes = "";

    [ObservableProperty]
    private string _ignoredDirs = "";

    private bool _showingSettings;
    private CancellationTokenSource? _saveDelay;
    private bool _savePending;

    // The update of the monitor that a save is waiting for; a flush at the end of the program waits for it too
    private Task _updateTask = Task.CompletedTask;

    /// <summary>
    /// How long the end of the program waits for the settings to be saved.
    /// </summary>
    public TimeSpan FlushTimeout { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Saves changes that are still waiting for the pause after typing, and waits for a save that is already running;
    /// call it before the program ends. It never throws: a value the monitor rejects, or a save that takes too long, is dropped
    /// because the program is ending and no field is left to show the problem in.
    /// </summary>
    public void FlushSettings()
    {
        _saveDelay?.Cancel();

        // Waiting on the window's thread for work that resumes on that thread would never end, so the monitor is called from the thread pool
        WaitForSave(_updateTask);
        if (!_savePending)
            return;

        _savePending = false;
        var updated = UpdatedSettings(IdleMinutes, PollSeconds, ActiveMinutes, IgnoredDirs);
        WaitForSave(Task.Run(() => _monitor.UpdateSettingsAsync(updated)));
    }

    // Waits for a save; a save that fails or takes too long is not worth stopping the program for
    private void WaitForSave(Task save)
    {
        try
        {
            save.Wait(FlushTimeout);
        }
        catch (AggregateException e) when (e.InnerExceptions.All(inner => IsExpected(inner) || inner is ObjectDisposedException or OperationCanceledException))
        {
        }
    }

    // The settings the fields of the settings page stand for
    private MonitorSettings UpdatedSettings(string idle, string poll, string active, string dirs) => _settings with
    {
        IdleMinutes = NumberOrNull(idle) ?? 0,
        PollSeconds = NumberOrNull(poll),
        ActiveMinutes = NumberOrNull(active),
        IgnoredDirectories = dirs.Split('\n'),
    };

    partial void OnIdleMinutesChanged(string value) => ScheduleSave();

    partial void OnPollSecondsChanged(string value) => ScheduleSave();

    partial void OnActiveMinutesChanged(string value) => ScheduleSave();

    partial void OnIgnoredDirsChanged(string value) => ScheduleSave();

    // Typing saves a moment after the last key
    private void ScheduleSave()
    {
        if (_showingSettings)
            return;

        _saveDelay?.Cancel();
        _saveDelay?.Dispose();
        _savePending = true;
        var delay = _saveDelay = new CancellationTokenSource();
        _ = Task.Delay(SettingsDelay, delay.Token).ContinueWith(
            t =>
            {
                if (!t.IsCanceled)
                    _post(() => SaveSettingsCommand.Execute(null));
            },
            TaskScheduler.Default);
    }

    /// <summary>How long the settings wait after the last change before they are saved.</summary>
    public TimeSpan SettingsDelay { get; set; } = TimeSpan.FromMilliseconds(700);

    private void ShowSettings()
    {
        _showingSettings = true;
        try
        {
            ShowSettingsFields();
        }
        finally
        {
            _showingSettings = false;
        }
    }

    private void ShowSettingsFields()
    {
        IdleMinutes = _settings.IdleMinutes.ToString(CultureInfo.InvariantCulture);
        PollSeconds = _settings.PollSeconds?.ToString(CultureInfo.InvariantCulture) ?? "";
        ActiveMinutes = _settings.ActiveMinutes?.ToString(CultureInfo.InvariantCulture) ?? "";
        IgnoredDirs = string.Join('\n', _settings.IgnoredDirectories);
    }

    private static int? NumberOrNull(string text) =>
        text.Trim().Length == 0 ? null : int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    // Saves run one after another, each starting from the result of the previous one
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    /// <summary>Saves the settings fields; a rejected value stays in its field next to the error.</summary>
    [RelayCommand]
    private async Task SaveSettings()
    {
        await _saveLock.WaitAsync();
        try
        {
            _settingsError = null;
            _savePending = false;
            var (sentIdle, sentPoll, sentActive, sentDirs) = (IdleMinutes, PollSeconds, ActiveMinutes, IgnoredDirs);
            var updated = UpdatedSettings(sentIdle, sentPoll, sentActive, sentDirs);
            try
            {
                var update = _monitor.UpdateSettingsAsync(updated);
                _updateTask = update;
                await update;
                _settings = _monitor.GetSettings();
                // The user may have typed on while the save ran, so a field is only rewritten when it still holds what was
                // sent and the saved value means something else (the text is not reformatted otherwise, which would move the caret)
                _showingSettings = true;
                try
                {
                    if (IdleMinutes == sentIdle && _settings.IdleMinutes != updated.IdleMinutes)
                        IdleMinutes = _settings.IdleMinutes.ToString(CultureInfo.InvariantCulture);
                    if (PollSeconds == sentPoll && _settings.PollSeconds != updated.PollSeconds)
                        PollSeconds = _settings.PollSeconds?.ToString(CultureInfo.InvariantCulture) ?? "";
                    if (ActiveMinutes == sentActive && _settings.ActiveMinutes != updated.ActiveMinutes)
                        ActiveMinutes = _settings.ActiveMinutes?.ToString(CultureInfo.InvariantCulture) ?? "";
                    var sentList = sentDirs.Split('\n').Select(d => d.Trim()).Where(d => d.Length > 0);
                    if (IgnoredDirs == sentDirs && !sentList.SequenceEqual(_settings.IgnoredDirectories))
                        IgnoredDirs = string.Join('\n', _settings.IgnoredDirectories);
                }
                finally
                {
                    _showingSettings = false;
                }
            }
            catch (Exception e) when (IsExpected(e))
            {
                _settingsError = e;
            }
        }
        finally
        {
            _saveLock.Release();
            OnPropertyChanged(nameof(SettingsError));
        }
    }

    // ---- Notifications

    [ObservableProperty]
    private bool _notifyNewCommit;

    [ObservableProperty]
    private bool _notifyNewOverlap;

    [ObservableProperty]
    private bool _notifyIdle;

    partial void OnNotifyNewCommitChanged(bool value) => SavePrefs(p => p.NotifyNewCommit = value);

    partial void OnNotifyNewOverlapChanged(bool value) => SavePrefs(p => p.NotifyNewOverlap = value);

    partial void OnNotifyIdleChanged(bool value) => SavePrefs(p => p.NotifyIdle = value);

    private void SavePrefs(Action<UiPrefs> change)
    {
        change(_prefs);
        _store.Save(_prefs);
    }

    private void HandleAlert(Alert alert)
    {
        var enabled = alert.Kind switch
        {
            AlertKind.NewCommit => NotifyNewCommit,
            AlertKind.NewOverlap => NotifyNewOverlap,
            _ => NotifyIdle,
        };
        if (!enabled || _prefs.MutedRepos.Contains(alert.RepositoryId))
            return;

        var key = alert.Kind switch { AlertKind.NewCommit => "newCommit", AlertKind.NewOverlap => "newOverlap", _ => "idle" };
        var title = _l.T($"alert.title.{key}", ("repo", alert.RepositoryName));
        var body = _l.Format(alert.Body);
        void Open()
        {
            if (_repos.All(r => r.Id != alert.RepositoryId))
                return;

            SelectRepo(alert.RepositoryId);
            if (alert.WorktreeId is not null)
                OpenFile(alert.WorktreeId, null);
        }

        // The window already holds the user's attention, so a message inside it is enough
        if (IsWindowActive() || !SystemNotify(title, body))
            Toast(title, body, Open);
    }

    // ---- About and updates

    [ObservableProperty]
    private string _version;

    [ObservableProperty]
    private string? _updateText;

    /// <summary>The page of the newer release.</summary>
    public string? UpdateUrl => _update is null ? null : _update.Url;

    /// <summary>Opens the page of the newer release.</summary>
    [RelayCommand]
    private void OpenUpdate()
    {
        if (UpdateUrl is { } url)
            ShellLauncher.OpenUrl(url);
    }

    /// <summary>Opens the settings window.</summary>
    [RelayCommand]
    private void OpenSettings(string? page) => ShowSettingsWindow(page ?? "general");

    /// <summary>The author, for the about page.</summary>
    public string Author => AppVersion.Author;

    /// <summary>The license, for the about page.</summary>
    public string License => AppVersion.License;

    /// <summary>The copyright line, for the about page.</summary>
    public string Copyright => AppVersion.Copyright;

    /// <summary>The address of the project page.</summary>
    public string RepositoryUrl => AppVersion.RepositoryUrl;

    /// <summary>Opens the project page.</summary>
    [RelayCommand]
    private void OpenRepositoryPage() => ShellLauncher.OpenUrl(AppVersion.RepositoryUrl);

    /// <summary>Opens the issue tracker.</summary>
    [RelayCommand]
    private void OpenIssues() => ShellLauncher.OpenUrl(AppVersion.RepositoryUrl + "/issues");

    // ---- Tray

    [ObservableProperty]
    private bool _closeToTray;

    /// <summary>Whether the system has a tray the program can use; Linux desktops often have none, so closing the window would lose it.</summary>
    public bool CanCloseToTray => TrayService.IsSupported;

    partial void OnCloseToTrayChanged(bool value) => SavePrefs(p => p.CloseToTray = value);

    /// <summary>The number of files several worktrees change, over all repositories; shown on the tray icon.</summary>
    public int OverlapTotal => _repos.Sum(r => r.Overlaps.Count);

    /// <summary>Whether any repository has overlaps whose lines touch.</summary>
    public bool HasRegionOverlap => _repos.Any(r => Fmt.RegionOverlaps(r.Overlaps) > 0);

    /// <summary>The number of repositories.</summary>
    public int RepoCount => _repos.Count;

    /// <summary>Checks for a newer release in the background; asks again a little later in case GitHub was slow.</summary>
    /// <returns>Whether a newer release was found.</returns>
    public async Task<bool> CheckForUpdateAsync(CancellationToken ct)
    {
        if (_updater is null)
            return false;

        try
        {
            var update = await _updater.CheckAsync(AppVersion.Current, ct);
            _post(() =>
            {
                _update = update;
                UpdateText = update is null ? null : _l.T("ui.updateAvailable", ("version", update.Latest));
                OnPropertyChanged(nameof(UpdateUrl));
            });
            return update is not null;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
