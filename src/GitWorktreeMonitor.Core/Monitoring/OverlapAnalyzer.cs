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
        var comparable = true;
        for (var i = 0; i < regions.Count; i++)
        {
            for (var j = i + 1; j < regions.Count; j++)
            {
                if (regions[i] is not { } first || regions[j] is not { } second || first.MergeBase != second.MergeBase)
                {
                    comparable = false;
                }
                else if (AnyTouching(first.Ranges, second.Ranges))
                {
                    return OverlapLevel.SameRegion;
                }
            }
        }

        return comparable ? OverlapLevel.SameFile : OverlapLevel.Unknown;
    }

    /// <summary>
    /// Sets the level of every overlap. Without a base branch, or beyond <see cref="MaxAnalyzed"/> files, the level stays unknown.
    /// </summary>
    /// <param name="overlaps">File-level overlaps, as found by <see cref="ConflictDetector"/>.</param>
    /// <param name="worktrees">The worktrees they were found in.</param>
    /// <param name="baseBranch">The effective base branch; null when there is none.</param>
    /// <param name="baseCommit">Current commit of the base branch, part of the cache key because it moves the fork points.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The overlaps in the same order, with their level filled in.</returns>
    public async Task<IReadOnlyList<Overlap>> AnalyzeAsync(
        IReadOnlyList<Overlap> overlaps, IReadOnlyList<WorktreeSnapshot> worktrees,
        string? baseBranch, string? baseCommit, CancellationToken ct)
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
                regions.Add(byId.TryGetValue(id, out var worktree)
                    ? await RegionsOfAsync(worktree, overlap.Path, baseBranch, baseCommit, used, ct)
                    : null);
            }

            result.Add(overlap with { Level = Classify(regions) });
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

        var key = $"{worktree.Id}|{path}|{worktree.HeadSha}|{baseCommit}|{uncommitted?.Fingerprint}|{sinceBase?.Fingerprint}";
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
