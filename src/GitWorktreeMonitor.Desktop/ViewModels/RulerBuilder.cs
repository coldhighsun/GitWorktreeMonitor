using CommunityToolkit.Mvvm.Input;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Desktop.Services;

namespace GitWorktreeMonitor.Desktop.ViewModels;

/// <summary>What the position ruler shows.</summary>
/// <param name="Message">A message instead of rows (no commits, no base branch); null when there are rows.</param>
/// <param name="Rows">The base branch row and one row per lane.</param>
/// <param name="Unrelated">Worktrees that cannot be placed.</param>
/// <param name="UnrelatedMessage">Explanation shown above the unplaced worktrees.</param>
public sealed record RulerView(string? Message, IReadOnlyList<RulerRowVM> Rows, IReadOnlyList<ChipVM> Unrelated, string? UnrelatedMessage);

/// <summary>Turns the ruler of a repository into rows the window can draw; the counterpart of the web page's ruler.js.</summary>
public sealed class RulerBuilder(Localizer l, HashSet<string> openRows, HashSet<string> fullLists, List<TimeAgo> clocks)
{
    private const int CollapsedCount = 10;
    private const int MaxDots = 6;
    private const double Inset = 12;
    private const double StopWidth = 48;
    private const double DotWidth = 14;
    private const double Tail = 36;
    private const double TrackHeight = 28;
    private const double Mid = 13;

    private static double StopX(int index) => Inset + index * StopWidth;

    /// <summary>Builds the view.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="selectedId">The selected worktree.</param>
    /// <param name="select">Selects a worktree.</param>
    public RulerView Build(RepositorySnapshot repo, string? selectedId, Action<string> select)
    {
        var ruler = repo.Ruler;
        var byId = repo.Worktrees.ToDictionary(w => w.Id);

        ChipVM? Chip(string id)
        {
            if (!byId.TryGetValue(id, out var w))
                return null;

            return new ChipVM
            {
                Name = Fmt.Label(l, w),
                Tip = string.Join('\n', new[] { Fmt.Label(l, w), w.Path, w.Error is null ? null : l.Format(w.Error) }.Where(s => !string.IsNullOrEmpty(s))),
                IsActive = w.IsActive,
                IsSelected = id == selectedId,
                MissingBadge = w.IsMissing ? l.T("ui.missing") : null,
                ErrorBadge = w.Error is null ? null : l.T("ui.error"),
                UncommittedBadge = w.Uncommitted.Count > 0 ? l.T("ui.uncommittedBadge", ("count", w.Uncommitted.Count)) : null,
                Select = new RelayCommand(() => select(id)),
            };
        }

        IReadOnlyList<ChipVM> Chips(IEnumerable<string> ids) => ids.Select(Chip).OfType<ChipVM>().ToList();

        var unrelated = Chips(ruler.UnrelatedWorktreeIds);
        if (ruler.Stops.Count == 0)
            return new RulerView(l.T(repo.BaseBranch is not null ? "ui.noCommits" : "ui.noBaseBranch"), [], unrelated, null);

        var stopIndex = ruler.Stops.Select((s, i) => (s.Sha, i)).ToDictionary(x => x.Sha, x => x.i);
        var tip = ruler.Stops[^1];
        var trackWidth = StopX(ruler.Stops.Count - 1) + MaxDots * DotWidth + Tail;

        List<MarkVM> Guides() => ruler.Stops.Select((_, i) => new MarkVM { Kind = MarkKind.Guide, X = StopX(i), Y = 0, W = 1, H = TrackHeight }).ToList();

        var onBase = ruler.Stops.Select(s => s.Sha).Concat(ruler.BaseCommits.Select(c => c.Sha)).ToHashSet();

        string NameOf(string sha)
        {
            if (onBase.Contains(sha))
                return repo.BaseBranch ?? "";

            var lane = ruler.Lanes.FirstOrDefault(x => x.Sha == sha);
            var names = lane?.WorktreeIds.Where(byId.ContainsKey).Select(id => Fmt.Label(l, byId[id])).ToList();
            return names is { Count: > 0 } ? string.Join(l.T("list.separator"), names) : Fmt.Short(sha);
        }

        var gaps = new List<MarkVM>();
        for (var i = 1; i < ruler.Stops.Count; i++)
        {
            var count = ruler.Stops[i - 1].CommitsToTip - ruler.Stops[i].CommitsToTip;
            gaps.Add(new MarkVM
            {
                Kind = MarkKind.Text, X = StopX(i - 1), Y = 0, W = StopWidth, H = 16, Text = $"⋯{count}",
                Tip = l.T("ui.commitGap", ("count", count)),
            });
        }

        var rows = new List<RulerRowVM>();

        var baseMarks = Guides();
        baseMarks.Add(new MarkVM { Kind = MarkKind.Line, X = StopX(0), Y = Mid, W = StopX(ruler.Stops.Count - 1) - StopX(0), H = 2, Main = true });
        baseMarks.AddRange(ruler.Stops.Select((s, i) => new MarkVM
        {
            Kind = MarkKind.Point, X = StopX(i) - 5, Y = Mid - 4, W = 10, H = 10, Main = true, Tip = Fmt.Short(s.Sha),
        }));
        rows.Add(MakeRow($"{repo.Id}:base", ruler.BaseCommits, above: true, isBase: true, baseName: repo.BaseBranch,
            chips: Chips(ruler.BaseWorktreeIds), marks: baseMarks,
            status: [new StatusPart(Fmt.Short(tip.Sha), "muted")], gaps: ruler.Stops.Count > 1 ? gaps : [], trackWidth));

        foreach (var lane in ruler.Lanes)
        {
            var from = StopX(stopIndex[lane.ForkSha]);
            var marks = Guides();
            var count = lane.Commits.Count;
            if (count == 0)
            {
                marks.Add(new MarkVM { Kind = MarkKind.Point, X = from - 5, Y = Mid - 4, W = 10, H = 10, Tip = Fmt.Short(lane.Sha) });
            }
            else
            {
                var shown = Math.Min(count, MaxDots);
                marks.Add(new MarkVM { Kind = MarkKind.Elbow, X = from, Y = 0, W = 2, H = Mid + 2 });
                marks.Add(new MarkVM { Kind = MarkKind.Line, X = from, Y = Mid, W = shown * DotWidth, H = 2 });
                var ordered = lane.Commits.Take(shown).Reverse().ToList();
                for (var i = 0; i < ordered.Count; i++)
                {
                    marks.Add(new MarkVM
                    {
                        Kind = MarkKind.Hollow, X = from + (i + 1) * DotWidth - 5, Y = Mid - 4, W = 10, H = 10,
                        Tip = $"{Fmt.Short(ordered[i].Sha)} {ordered[i].Subject}",
                    });
                }

                if (count > shown)
                    marks.Add(new MarkVM { Kind = MarkKind.Text, X = from + shown * DotWidth + 10, Y = 4, W = 40, H = 16, Text = $"+{count - shown}" });
            }

            var status = new List<StatusPart>();
            foreach (var w in lane.WorktreeIds.Where(byId.ContainsKey).Select(id => byId[id]))
            {
                if (w.BaseOverride is not null && w.BaseOverride == w.BaseBranch)
                    status.Add(new StatusPart(l.T("ui.ownBase", ("base", w.BaseOverride)), "muted", l.T("ui.ownBaseRuler", ("base", repo.BaseBranch))));
            }

            if (lane.Relation is { } relation)
            {
                status.Add(new StatusPart(l.T($"ui.relation.{Camel(relation)}", ("base", repo.BaseBranch)), Camel(relation)));
            }

            if (lane.Ahead > 0)
                status.Add(new StatusPart($"↑{lane.Ahead}", "plus"));
            if (lane.Behind > 0)
                status.Add(new StatusPart($"↓{lane.Behind}", "minus"));
            if (lane.StackedOnSha is { } stacked)
                status.Add(new StatusPart(l.T("ui.stackedOn", ("name", NameOf(stacked))), "muted"));
            foreach (var merged in lane.MergedFrom)
                status.Add(new StatusPart(l.T("ui.mergedFrom", ("name", NameOf(merged))), "merged"));

            rows.Add(MakeRow($"{repo.Id}:{lane.WorktreeIds[0]}", lane.Commits, above: false, isBase: false, baseName: null,
                chips: Chips(lane.WorktreeIds), marks: marks, status: status, gaps: [], trackWidth));
        }

        return new RulerView(null, rows, unrelated, unrelated.Count > 0 ? l.T("ui.unrelated") : null);
    }

    private static string Camel(BaseRelation relation) => relation switch
    {
        BaseRelation.Synced => "synced",
        BaseRelation.FastForward => "fastForward",
        BaseRelation.Diverged => "diverged",
        _ => "behind",
    };

    private RulerRowVM MakeRow(
        string key, IReadOnlyList<CommitInfo> commits, bool above, bool isBase, string? baseName,
        IReadOnlyList<ChipVM> chips, IReadOnlyList<MarkVM> marks, IReadOnlyList<StatusPart> status, IReadOnlyList<MarkVM> gaps, double trackWidth)
    {
        RulerRowVM? row = null;

        // Commits arrive newest first and are listed oldest first, so the hidden older ones belong on top
        void Fill()
        {
            var showAll = fullLists.Contains(key);
            var shown = showAll ? commits : commits.Take(CollapsedCount).ToList();
            var hidden = commits.Count - shown.Count;
            row!.MoreText = hidden > 0 ? l.T("ui.moreCommits", ("count", hidden)) : null;
            row.Commits = shown.Reverse().Select(c =>
            {
                var time = new TimeAgo(c.Time);
                clocks.Add(time);
                return new CommitRowVM(Fmt.Short(c.Sha), c.Subject, time);
            }).ToList();
        }

        row = new RulerRowVM
        {
            Key = key,
            IsBase = isBase,
            BaseName = baseName,
            Chips = chips,
            Marks = marks,
            Gaps = gaps,
            Status = status,
            TrackWidth = trackWidth,
            CanToggle = commits.Count > 0,
            Above = above,
            Toggle = new RelayCommand(() =>
            {
                if (!openRows.Remove(key))
                    openRows.Add(key);
                row!.IsOpen = openRows.Contains(key);
            }),
            ShowAll = new RelayCommand(() =>
            {
                fullLists.Add(key);
                Fill();
            }),
        };
        Fill();
        row.IsOpen = commits.Count > 0 && openRows.Contains(key);
        return row;
    }
}
