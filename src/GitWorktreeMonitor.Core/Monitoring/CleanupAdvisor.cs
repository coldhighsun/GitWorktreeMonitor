using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>
/// Decides which worktrees look safe to remove. It only advises; nothing is ever removed by this tool.
/// </summary>
public static class CleanupAdvisor
{
    /// <summary>
    /// Returns why a worktree may be removed, or null when it should be kept.
    /// Squash and rebase merges are not detected: the branch commits are not ancestors of the base branch then.
    /// </summary>
    /// <param name="worktree">The worktree, with its activity fields already filled in.</param>
    /// <param name="baseBranch">The effective base branch; null when there is none.</param>
    /// <returns>The hint, or null.</returns>
    public static CleanupHint? Advise(WorktreeSnapshot worktree, string? baseBranch)
    {
        // The main worktree cannot be removed, and a locked one is protected on purpose
        if (worktree.IsMain || worktree.IsLocked)
        {
            return null;
        }

        if (worktree.IsMissing)
        {
            return CleanupHint.Missing;
        }

        var untouched = worktree.Uncommitted.Count == 0 && worktree.OmittedFiles == 0;
        return worktree is { Error: null, IsActive: false, Ahead: 0, BranchAdvanced: true }
            && untouched
            && baseBranch is not null
            && worktree.Branch is { } branch
            && !IsBase(branch, baseBranch)
                ? CleanupHint.Merged
                : null;
    }

    // A worktree on main must not be called merged when the base is origin/main, or the other way round
    private static bool IsBase(string branch, string baseBranch) =>
        branch == baseBranch || baseBranch.EndsWith('/' + branch, StringComparison.Ordinal);
}
