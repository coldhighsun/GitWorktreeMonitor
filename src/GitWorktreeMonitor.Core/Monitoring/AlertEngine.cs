using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>判定需要提醒用户的事件。</summary>
public sealed class AlertEngine
{
    private const int MaxSeparateOverlaps = 5;
    private readonly Lock _gate = new();

    // 本进程内见过活动、尚未发过静默提醒的 worktree
    private readonly Dictionary<string, (string RepositoryId, DateTimeOffset LastActivity)> _armed = [];

    /// <summary>每次刷新调用一次，即使快照没有变化。</summary>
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
                $"新提交 · {current.Name}", $"{Label(worktrees[entry.WorktreeId])}：{entry.Detail}", now));
        }

        if (previous is not null)
        {
            var known = previous.Overlaps.Select(OverlapKey).ToHashSet();
            var added = current.Overlaps.Where(o => !known.Contains(OverlapKey(o))).ToList();
            Alert OverlapAlert(Overlap first, string body) => new(
                $"overlap:{current.Id}:{OverlapKey(first)}", AlertKind.NewOverlap, current.Id, null,
                $"重叠改动 · {current.Name}", body, now);

            // 一次冒出很多重叠时只发一条汇总，避免通知刷屏
            if (added.Count > MaxSeparateOverlaps)
            {
                alerts.Add(OverlapAlert(added[0], $"{added.Count} 个文件出现重叠改动，例如 {added[0].Path}"));
            }
            else
            {
                foreach (var overlap in added)
                {
                    var names = string.Join("、", overlap.WorktreeIds.Where(worktrees.ContainsKey).Select(id => Label(worktrees[id])));
                    alerts.Add(OverlapAlert(overlap, $"{overlap.Path} 同时被 {names} 修改"));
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
                        $"已静默 · {current.Name}", $"{Label(worktree)} 已 {minutes} 分钟没有变化", now));
                }
            }
        }

        return alerts;
    }

    private static string OverlapKey(Overlap overlap) => $"{overlap.Path}:{string.Join(',', overlap.WorktreeIds)}";

    private static string Label(WorktreeSnapshot worktree) => worktree.Branch ?? worktree.Name;
}
