# Position Ruler Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the indented fork tree on the graph tab with a ruler that shows how each worktree relates to the base branch.

**Architecture:** `TopologyBuilder` keeps producing the fork tree, now a Core-only type. A new pure `RulerBuilder` turns that tree plus the worktree snapshots into the `Ruler` contract; the page only draws it.

**Tech Stack:** .NET 11, xUnit, plain ES modules.

**Spec:** `docs/superpowers/specs/2026-11-28-position-ruler-design.md`

## Global Constraints

- No git command that writes; no new dependencies.
- Code comments in English; UI text in both `zh` and `en` blocks of `i18n.js`.
- CSP is `default-src 'self'`: no `style` attributes, use `node.style.setProperty`.
- No AI attribution in commit messages.

## Review Focus

- No base branch: message plus every worktree chip, no crash.
- Base branch without any worktree, or only one stop: the axis still draws.
- Missing directory (null ahead/behind): row without a status label, says why.
- Very long branch: at most 6 dots plus `+n`; commit list collapses at 10.
- Redraw on every repository event keeps expanded rows.

---

### Task 1: Ruler data

**Files:**
- Modify: `src/GitWorktreeMonitor.Contracts/Models.cs`, `src/GitWorktreeMonitor.Core/Monitoring/TopologyBuilder.cs`, `src/GitWorktreeMonitor.Core/Monitoring/RepositoryMonitor.cs`, `src/GitWorktreeMonitor.Server/Program.cs`
- Create: `src/GitWorktreeMonitor.Core/Monitoring/RulerBuilder.cs`
- Test: `tests/GitWorktreeMonitor.Core.Tests/RulerBuilderTests.cs`, `Snapshots.cs`, `MonitorServiceTests.cs`

**Interfaces (Produces):**
- `enum BaseRelation { Synced, FastForward, Diverged, Behind }`
- `record RulerStop(string Sha, int CommitsToTip)`
- `record Lane(string Sha, IReadOnlyList<string> WorktreeIds, string ForkSha, IReadOnlyList<CommitInfo> Commits, IReadOnlyList<string> MergedFrom, string? StackedOnSha, int? Ahead, int? Behind, BaseRelation? Relation)`
- `record Ruler(IReadOnlyList<string> BaseWorktreeIds, IReadOnlyList<RulerStop> Stops, IReadOnlyList<CommitInfo> BaseCommits, IReadOnlyList<Lane> Lanes, IReadOnlyList<string> UnrelatedWorktreeIds)`; `Stops` run oldest to tip, `Commits` newest first
- `static Ruler RulerBuilder.Build(Topology topology, IReadOnlyList<WorktreeSnapshot> worktrees, string? baseBranch)`
- `RepositorySnapshot.Ruler`

- [ ] Write `RulerBuilderTests` and run them: expected to fail to compile
- [ ] Add the contracts, move `Topology`/`TopologyNode` into Core, implement `RulerBuilder`: walk trunk nodes from the tip down, emit side subtrees depth first, then the lane of the trunk node itself
- [ ] `RepositoryMonitor` caches the tree and calls `RulerBuilder` on every read; drop the raised JSON depth
- [ ] `dotnet test` passes; commit `feat: derive position ruler from the fork tree`

### Task 2: Ruler view

**Files:**
- Create: `src/GitWorktreeMonitor.Server/wwwroot/ruler.js` (delete `topology.js`)
- Modify: `wwwroot/app.js`, `wwwroot/styles.css`, `wwwroot/i18n.js`, `README.md`, `README.zh-CN.md`

**Interfaces:** `renderRuler(container, repo, selectedId, onSelect)`

- [ ] Draw the view as the spec describes; add keys `ui.noBaseBranch`, `ui.stackedOn`, `ui.toggleCommits`, `ui.commitGap`, `ui.relation.{synced,fastForward,diverged,behind}`; remove `ui.sharedCommits`, `ui.ownCommits`, `ui.baseAhead`
- [ ] `dotnet test` passes
- [ ] Run the server on a scratch repository with every state; compare with `git rev-list --left-right --count`; check both languages, both themes, narrow width, clean console
- [ ] Commit `feat: show worktrees on a position ruler`
