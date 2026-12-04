using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Git;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>
/// Refines file-level overlaps by comparing the changed lines of each worktree, so that two worktrees editing
/// different parts of one file are told apart from two editing the same lines. Not thread-safe: one instance per repository.
/// </summary>
/// <param name="reader">Reads the changed lines through git.</param>
public sealed class OverlapAnalyzer(RepositoryReader reader)
{
    /// <summary>Most overlapping files analysed per run; each costs a couple of git commands per worktree.</summary>
    public const int MaxAnalyzed = 50;

    /// <summary>Results of the last run, so unchanged files are not read again; null marks "cannot be told".</summary>
    private Dictionary<string, ChangedRegions?> _cache = [];

    /// <summary>
    /// Decides how closely the changes of several worktrees to one file touch. Runs counted from different fork points,
    /// or runs that could not be read, are not comparable and leave the answer open unless another pair already conflicts.
    /// </summary>
    /// <param name="regions">One entry per worktree; null where the changed lines could not be read.</param>
    /// <returns>The level of the whole group.</returns>
    public static OverlapLevel Classify(IReadOnlyList<ChangedRegions?> regions)
    {
        var each = ClassifyEach(regions);
        if (each.Contains(OverlapLevel.SameRegion))
        {
            return OverlapLevel.SameRegion;
        }

        return each.Contains(OverlapLevel.Unknown) ? OverlapLevel.Unknown : OverlapLevel.SameFile;
    }

    /// <summary>
    /// Decides, for each worktree, how closely its changes to one file touch those of any other worktree: it is
    /// <see cref="OverlapLevel.SameRegion"/> if it touches at least one other, otherwise <see cref="OverlapLevel.Unknown"/>
    /// if it could not be compared with at least one other, otherwise <see cref="OverlapLevel.SameFile"/>.
    /// </summary>
    /// <param name="regions">One entry per worktree; null where the changed lines could not be read.</param>
    /// <returns>One level per entry, in the same order.</returns>
    public static OverlapLevel[] ClassifyEach(IReadOnlyList<ChangedRegions?> regions)
    {
        var levels = new OverlapLevel[regions.Count];
        Array.Fill(levels, OverlapLevel.SameFile);
        for (var i = 0; i < regions.Count; i++)
        {
            for (var j = i + 1; j < regions.Count; j++)
            {
                OverlapLevel pair;
                if (regions[i] is not { } first || regions[j] is not { } second || first.MergeBase != second.MergeBase)
                {
                    pair = OverlapLevel.Unknown;
                }
                else
                {
                    pair = AnyTouching(first.Ranges, second.Ranges) ? OverlapLevel.SameRegion : OverlapLevel.SameFile;
                }

                // SameRegion outranks Unknown, which outranks SameFile
                levels[i] = Stronger(levels[i], pair);
                levels[j] = Stronger(levels[j], pair);
            }
        }

        return levels;
    }

    /// <summary>
    /// Finds, for each worktree, which others changed lines that touch its own. Worktrees that cannot be compared are not paired.
    /// </summary>
    /// <param name="regions">One entry per worktree; null where the changed lines could not be read.</param>
    /// <returns>One list of indexes per entry, in the same order; empty where nothing touches.</returns>
    public static List<int>[] TouchingEach(IReadOnlyList<ChangedRegions?> regions)
    {
        var touching = regions.Select(_ => new List<int>()).ToArray();
        for (var i = 0; i < regions.Count; i++)
        {
            for (var j = i + 1; j < regions.Count; j++)
            {
                if (regions[i] is { } first && regions[j] is { } second
                    && first.MergeBase == second.MergeBase && AnyTouching(first.Ranges, second.Ranges))
                {
                    touching[i].Add(j);
                    touching[j].Add(i);
                }
            }
        }

        return touching;
    }

    /// <summary>The more worrying of two levels.</summary>
    private static OverlapLevel Stronger(OverlapLevel a, OverlapLevel b) =>
        Rank(a) >= Rank(b) ? a : b;

    /// <summary>Orders the levels by how much attention they deserve.</summary>
    private static int Rank(OverlapLevel level) => level switch
    {
        OverlapLevel.SameRegion => 2,
        OverlapLevel.Unknown => 1,
        _ => 0,
    };

    /// <summary>
    /// Sets the level of every overlap. Without a base branch, or beyond <see cref="MaxAnalyzed"/> files, the level stays unknown.
    /// </summary>
    /// <param name="overlaps">File-level overlaps, as found by <see cref="ConflictDetector"/>.</param>
    /// <param name="worktrees">The worktrees they were found in.</param>
    /// <param name="baseBranch">The effective base branch; null when there is none.</param>
    /// <param name="baseCommit">Current commit of the base branch, part of the cache key because it moves the fork points.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <param name="worktreeBases">
    /// The base branch and its commit for worktrees that do not use the repository's; the others use <paramref name="baseBranch"/>.
    /// Worktrees forked from different bases rarely share a fork point, which makes their overlap <see cref="OverlapLevel.Unknown"/>.
    /// </param>
    /// <returns>The overlaps in the same order, with their level filled in.</returns>
    public async Task<IReadOnlyList<Overlap>> AnalyzeAsync(
        IReadOnlyList<Overlap> overlaps, IReadOnlyList<WorktreeSnapshot> worktrees,
        string? baseBranch, string? baseCommit, CancellationToken ct,
        IReadOnlyDictionary<string, (string? Branch, string? Commit)>? worktreeBases = null)
    {
        if (overlaps.Count == 0 || baseBranch is null)
        {
            _cache = [];
            return overlaps;
        }

        var byId = worktrees.ToDictionary(w => w.Id);
        var used = new Dictionary<string, ChangedRegions?>();
        var result = new List<Overlap>(overlaps.Count);
        foreach (var (index, overlap) in overlaps.Index())
        {
            if (index >= MaxAnalyzed)
            {
                result.Add(overlap);
                continue;
            }

            var regions = new List<ChangedRegions?>();
            foreach (var id in overlap.WorktreeIds)
            {
                var (branch, commit) = worktreeBases is not null && worktreeBases.TryGetValue(id, out var own)
                    && own.Branch is not null ? own : (baseBranch, baseCommit);
                regions.Add(byId.TryGetValue(id, out var worktree)
                    ? await RegionsOfAsync(worktree, overlap.Path, branch!, commit, used, ct)
                    : null);
            }

            var each = ClassifyEach(regions);
            var levels = new Dictionary<string, OverlapLevel>();
            foreach (var (position, id) in overlap.WorktreeIds.Index())
            {
                levels[id] = each[position];
            }

            var ids = overlap.WorktreeIds;
            var touching = new Dictionary<string, IReadOnlyList<string>>();
            foreach (var (position, others) in TouchingEach(regions).Index().Where(pair => pair.Item.Count > 0))
            {
                touching[ids[position]] = others.Select(other => ids[other]).ToList();
            }

            result.Add(overlap with { Level = Classify(regions), Levels = levels, Touching = touching });
        }

        _cache = used;
        return result;
    }

    /// <summary>Whether any run of one sorted list touches a run of the other.</summary>
    private static bool AnyTouching(IReadOnlyList<LineRange> first, IReadOnlyList<LineRange> second)
    {
        int i = 0, j = 0;
        while (i < first.Count && j < second.Count)
        {
            if (first[i].Touches(second[j]))
            {
                return true;
            }

            // Neither touches: the run that ends first cannot touch anything further in the other list
            if (first[i].End < second[j].End)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return false;
    }

    /// <summary>Reads, or recalls from the last run, where one worktree changed one file.</summary>
    private async Task<ChangedRegions?> RegionsOfAsync(
        WorktreeSnapshot worktree, string path, string baseBranch, string? baseCommit,
        Dictionary<string, ChangedRegions?> used, CancellationToken ct)
    {
        var uncommitted = worktree.Uncommitted.FirstOrDefault(f => f.Path == path);
        var sinceBase = worktree.SinceBase.FirstOrDefault(f => f.Path == path);
        var file = uncommitted ?? sinceBase;
        // Binary files have no lines, and a rename or conflict changes what the old line numbers refer to
        if (file is null || worktree.HeadSha is null || worktree.IsMissing || worktree.Error is not null
            || uncommitted is { IsBinary: true } || sinceBase is { IsBinary: true }
            || uncommitted is { Kind: ChangeKind.Renamed or ChangeKind.Conflicted }
            || sinceBase is { Kind: ChangeKind.Renamed or ChangeKind.Conflicted })
        {
            return null;
        }

        var key = $"{worktree.Id}|{path}|{worktree.HeadSha}|{baseBranch}|{baseCommit}|{uncommitted?.Fingerprint}|{sinceBase?.Fingerprint}";
        if (_cache.TryGetValue(key, out var cached))
        {
            used[key] = cached;
            return cached;
        }

        try
        {
            var regions = await reader.ReadChangedRegionsAsync(
                worktree.Path, path, file.Kind == ChangeKind.Untracked, baseBranch, ct);
            used[key] = regions;
            return regions;
        }
        catch (GitException)
        {
            // Unreadable this time; not remembered, so the next run tries again
            return null;
        }
    }
}
