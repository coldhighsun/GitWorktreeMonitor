using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Decides which events the user should be alerted about.</summary>
public sealed class AlertEngine
{
    private const int MaxSeparateOverlaps = 5;
    private readonly Lock _gate = new();

    // Worktrees seen active by this process that have not had a quiet alert yet
    private readonly Dictionary<string, (string RepositoryId, DateTimeOffset LastActivity)> _armed = [];

    /// <summary>Call once per refresh, even if the snapshot did not change.</summary>
    public IReadOnlyList<Alert> Evaluate(
        RepositorySnapshot? previous, RepositorySnapshot current,
        IReadOnlyList<ActivityEntry> entries, TimeSpan idleAfter, DateTimeOffset now)
    {
        var alerts = new List<Alert>();
        var worktrees = current.Worktrees.ToDictionary(w => w.Id);

        foreach (var entry in entries.Where(e => e.Kind == ActivityKind.Committed))
        {
            var sha = worktrees[entry.WorktreeId].HeadSha;
            alerts.Add(new Alert(
                $"commit:{entry.WorktreeId}:{sha}", AlertKind.NewCommit, current.Id, entry.WorktreeId,
                current.Name,
                UiText.Of(TextCodes.AlertCommit, ("worktree", Label(worktrees[entry.WorktreeId])), ("commit", entry.Detail)),
                now));
        }

        if (previous is not null)
        {
            // Two worktrees editing different parts of one file are shown but not announced; an overlap that
            // later reaches the same lines counts as new, because only then does it deserve a notification
            var known = previous.Overlaps.Where(IsAlertable).Select(OverlapKey).ToHashSet();
            var added = current.Overlaps.Where(o => IsAlertable(o) && !known.Contains(OverlapKey(o))).ToList();
            Alert OverlapAlert(Overlap first, UiText body) => new(
                $"overlap:{current.Id}:{OverlapKey(first)}", AlertKind.NewOverlap, current.Id, null,
                current.Name, body, now);

            // Send a single summary when many overlaps appear at once, to avoid a flood of notifications
            if (added.Count > MaxSeparateOverlaps)
            {
                alerts.Add(OverlapAlert(added[0],
                    UiText.Of(TextCodes.AlertOverlaps, ("count", added.Count), ("path", added[0].Path))));
            }
            else
            {
                foreach (var overlap in added)
                {
                    var names = overlap.WorktreeIds.Where(worktrees.ContainsKey).Select(id => Label(worktrees[id])).ToList();
                    var code = overlap.Level == OverlapLevel.SameRegion ? TextCodes.AlertRegionOverlap : TextCodes.AlertOverlap;
                    alerts.Add(OverlapAlert(overlap, UiText.Of(code, ("path", overlap.Path)) with { Items = names }));
                }
            }
        }

        lock (_gate)
        {
            foreach (var entry in entries.Where(e => e.Kind != ActivityKind.WorktreeRemoved))
                _armed[entry.WorktreeId] = (current.Id, now);

            foreach (var (id, state) in _armed.Where(a => a.Value.RepositoryId == current.Id).ToList())
            {
                if (!worktrees.TryGetValue(id, out var worktree))
                {
                    _armed.Remove(id);
                }
                else if (now - state.LastActivity >= idleAfter)
                {
                    _armed.Remove(id);
                    var minutes = (int)(now - state.LastActivity).TotalMinutes;
                    alerts.Add(new Alert(
                        $"idle:{id}:{state.LastActivity.Ticks}", AlertKind.Idle, current.Id, id,
                        current.Name,
                        UiText.Of(TextCodes.AlertIdle, ("worktree", Label(worktree)), ("minutes", minutes)),
                        now));
                }
            }
        }

        return alerts;
    }

    /// <summary>
    /// Whether an overlap is worth a notification: everything except a file whose changed lines are known not to touch.
    /// </summary>
    /// <param name="overlap">The overlap.</param>
    /// <returns>False only for <see cref="OverlapLevel.SameFile"/>.</returns>
    private static bool IsAlertable(Overlap overlap) => overlap.Level != OverlapLevel.SameFile;

    private static string OverlapKey(Overlap overlap) => $"{overlap.Path}:{string.Join(',', overlap.WorktreeIds)}";

    private static string Label(WorktreeSnapshot worktree) => worktree.Branch ?? worktree.Name;
}
