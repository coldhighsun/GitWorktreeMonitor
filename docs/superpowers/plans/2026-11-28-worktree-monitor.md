# Git Worktree Monitor Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 本地网页面板，实时监控多个仓库的全部 git worktree（状态、diff、时间线、冲突预警、通知、分叉树）。

**Architecture:** 单向分层 `Server → Core → Git → Contracts`。Git 层只读调用 git 并解析输出；Core 持有监控与全部业务判定，对外只暴露 `IMonitorService`；Server 仅做 HTTP/SSE 与静态网页。

**Tech Stack:** .NET 11、ASP.NET Core Minimal API、`TypedResults.ServerSentEvents`、xUnit v3（Microsoft.Testing.Platform）、免构建 ES Modules 前端。

**Spec:** `docs/superpowers/specs/2026-11-28-worktree-monitor-design.md`

## Global Constraints

- 所有项目 `net11.0`（`Directory.Build.props`），`global.json` 固定 SDK `11.0.100`、`rollForward: latestFeature`；`Nullable`、`ImplicitUsings`、`TreatWarningsAsErrors` 开启
- 版本集中在 `Directory.Packages.props`：`Microsoft.Extensions.*` 与 `Microsoft.AspNetCore.Mvc.Testing` 用 `11.0.0`，`xunit.v3` 用 `4.0.3`
- 运行时代码只用微软官方包；前端无 npm 依赖
- Contracts 无任何依赖；Core 不引用 ASP.NET
- 对被监控仓库**只读**：env `GIT_OPTIONAL_LOCKS=0`、`LC_ALL=C`；固定参数 `-c core.fsmonitor=false -c core.quotepath=false`；diff 带 `--no-ext-diff --no-textconv`；参数只经 `ProcessStartInfo.ArgumentList`
- 只监听 `127.0.0.1`，默认端口 5199
- 数值：防抖 500 ms / 最长 2 s；轮询 5 s；活跃窗口 2 min；静默提醒默认 5 min；时间线合并窗口 30 s、每仓库 2000 条；diff 上限 500 KB；提交图上限 2000
- 界面中文，浅色/深色跟随系统；前端渲染用 `textContent`，禁止把仓库数据写进 `innerHTML`
- 提交信息用 Conventional Commits，**不加** `Co-Authored-By` 或任何 AI 署名

## Review Focus

1. 刷新时 worktree 正被删除或 git 命令失败 → 该项标缺失/错误，其余照常（Task 3 `MissingWorktree_IsFlagged_OthersStillRead`）
2. 添加的路径不存在、不是仓库或是裸仓库 → 明确中文错误，不写入配置（Task 7 `Add_InvalidPath_Throws`）
3. 尚无任何提交的新仓库 → 显示未跟踪文件，不崩溃（Task 3 `UnbornHead_ListsUntracked`）
4. 依赖目录未被忽略、产生上万个未跟踪文件 → 列表截到 2000 并显示省略数，超过 1 MB 的文件不数行（Task 3 `HugeUntracked_IsCapped`）
5. 进程被强杀导致配置或时间线文件损坏 → 正常启动，坏行跳过、坏配置改名 `.bad`（Task 6）

---

## File Structure

```
global.json, Directory.Build.props, Directory.Packages.props, GitWorktreeMonitor.slnx, .gitignore, README.md
src/GitWorktreeMonitor.Contracts/  Models.cs, Diff.cs, Activity.cs, Settings.cs, Events.cs, IMonitorService.cs
src/GitWorktreeMonitor.Git/        GitRunner.cs, GitParsers.cs, DiffParser.cs, PathIds.cs, RepositoryReader.cs
src/GitWorktreeMonitor.Core/       Monitoring/{TopologyBuilder,SnapshotDiffer,ConflictDetector,AlertEngine,
                                   Debouncer,WorktreeRouter,ChangeWatcher,RepositoryMonitor,MonitorService,
                                   EventBroadcaster}.cs, Storage/{ConfigStore,TimelineStore}.cs,
                                   MonitorOptions.cs, ServiceCollectionExtensions.cs
src/GitWorktreeMonitor.Server/     Program.cs, Api/{Endpoints,EventStream,LocalRequestGuard}.cs,
                                   wwwroot/{index.html,styles.css,app.js,api.js,views.js,diff.js,topology.js,notify.js}
tests/Shared/TestRepo.cs           临时目录里的真实仓库（链接进三个测试项目）
tests/GitWorktreeMonitor.{Git,Core,Server}.Tests/
```

---

### Task 1: 解决方案骨架与 Contracts

**Files:** Create 根目录配置文件、四个 `src` 项目、三个测试项目、Contracts 全部文件；Test `tests/GitWorktreeMonitor.Core.Tests/ArchitectureTests.cs`

**Interfaces — Produces**（namespace `GitWorktreeMonitor.Contracts`，全部 `public`，record 均 `sealed`）：

```csharp
enum ChangeKind { Added, Modified, Deleted, Renamed, Untracked, Conflicted }
enum DiffScope { Uncommitted, Base }
record FileChange(string Path, string? OldPath, ChangeKind Kind, int Added, int Removed, bool IsBinary, string Fingerprint);
record CommitInfo(string Sha, string Subject, DateTimeOffset Time);
record WorktreeSnapshot(string Id, string Path, string Name, string? Branch, string? HeadSha, bool IsMain, bool IsMissing,
    int? Ahead, int? Behind, CommitInfo? Head, IReadOnlyList<FileChange> Uncommitted, IReadOnlyList<FileChange> SinceBase,
    int OmittedFiles, DateTimeOffset? LastActivity, bool IsActive, string? Error);
record Overlap(string Path, IReadOnlyList<string> WorktreeIds);
record TopologyNode(string Sha, string Subject, int CommitsFromParent, IReadOnlyList<string> WorktreeIds,
    bool IsBaseHead, bool IsOnTrunk, IReadOnlyList<string> MergedFrom, IReadOnlyList<TopologyNode> Children);
record Topology(IReadOnlyList<TopologyNode> Roots, IReadOnlyList<string> UnrelatedWorktreeIds);
record RepositorySnapshot(string Id, string Name, string Path, string? BaseBranch, IReadOnlyList<WorktreeSnapshot> Worktrees,
    IReadOnlyList<Overlap> Overlaps, Topology Topology, string? Error);

enum DiffLineKind { Context, Added, Removed }
record DiffLine(DiffLineKind Kind, int? OldNumber, int? NewNumber, string Text);
record DiffHunk(string Header, IReadOnlyList<DiffLine> Lines);
record FileDiff(string Path, bool IsBinary, bool IsTruncated, IReadOnlyList<DiffHunk> Hunks);

enum ActivityKind { FileChanged, FileModified, FileReverted, Committed, HeadMoved, BranchSwitched, WorktreeAdded, WorktreeRemoved }
record ActivityEntry(string Id, DateTimeOffset Time, string RepositoryId, string WorktreeId, string WorktreeName,
    ActivityKind Kind, string? Path, string Detail);
enum AlertKind { NewCommit, NewOverlap, Idle }
record Alert(string Key, AlertKind Kind, string RepositoryId, string? WorktreeId, string Title, string Body, DateTimeOffset Time);

record MonitorSettings(int IdleMinutes = 5);
record RepositoryConfig(string Id, string Path, string? BaseBranch);

abstract record MonitorEvent;
record Synchronized(IReadOnlyList<RepositorySnapshot> Repositories) : MonitorEvent;
record RepositoryUpdated(RepositorySnapshot Repository) : MonitorEvent;
record RepositoryRemoved(string RepositoryId) : MonitorEvent;
record ActivityRecorded(ActivityEntry Entry) : MonitorEvent;
record AlertRaised(Alert Alert) : MonitorEvent;

class MonitorException(string message) : Exception(message);

interface IMonitorService {
    IReadOnlyList<RepositorySnapshot> GetRepositories();
    Task<RepositorySnapshot> AddRepositoryAsync(string path, CancellationToken ct = default);
    Task<bool> RemoveRepositoryAsync(string repositoryId, CancellationToken ct = default);
    Task<RepositorySnapshot?> SetBaseBranchAsync(string repositoryId, string? baseBranch, CancellationToken ct = default);
    MonitorSettings GetSettings();
    Task UpdateSettingsAsync(MonitorSettings settings, CancellationToken ct = default);
    IReadOnlyList<ActivityEntry> GetTimeline(string repositoryId, int limit = 200);
    Task<FileDiff?> GetDiffAsync(string worktreeId, string path, DiffScope scope, CancellationToken ct = default);
    IAsyncEnumerable<MonitorEvent> SubscribeAsync(CancellationToken ct);   // 第一个事件恒为 Synchronized
}
```

- [ ] **Step 1:** 建 `.gitignore`（`dotnet new gitignore`）、`global.json`（含 `"test": { "runner": "Microsoft.Testing.Platform" }`）、props 文件、`.slnx` 与七个项目及引用关系
- [ ] **Step 2: 写测试** `ArchitectureTests`：

```csharp
[Fact] void Contracts_HasNoProjectOrPackageReferences() =>
    Assert.DoesNotContain(typeof(IMonitorService).Assembly.GetReferencedAssemblies(),
        a => a.Name!.StartsWith("GitWorktreeMonitor") || a.Name.StartsWith("Microsoft."));
[Fact] void Core_DoesNotReferenceAspNet() =>
    Assert.DoesNotContain(Assembly.Load("GitWorktreeMonitor.Core").GetReferencedAssemblies(),
        a => a.Name!.StartsWith("Microsoft.AspNetCore"));
```

- [ ] **Step 3:** 写 Contracts 类型（公开成员带中文 XML 注释，短的 `<param>` 单行）
- [ ] **Step 4:** `dotnet test` → 0 警告，2 个测试通过
- [ ] **Step 5:** Commit `chore: scaffold layered solution and contracts`

### Task 2: Git 输出解析器与 diff 解析

**Files:** Create `Git/GitParsers.cs`, `Git/DiffParser.cs`；Test `Git.Tests/GitParsersTests.cs`, `DiffParserTests.cs`

**Interfaces — Produces:**

```csharp
record WorktreeEntry(string Path, string? HeadSha, string? Branch, bool IsBare, bool IsDetached, bool IsPrunable);
record StatusEntry(string Path, string? OldPath, ChangeKind Kind);
record StatusResult(string? Branch, string? HeadSha, IReadOnlyList<StatusEntry> Entries);
record LineStat(int Added, int Removed, bool IsBinary);
record CommitNode(string Sha, IReadOnlyList<string> Parents, string Subject, DateTimeOffset Time);
static class GitParsers {
    IReadOnlyList<WorktreeEntry> ParseWorktreeList(string output);          // worktree list --porcelain -z
    StatusResult ParseStatus(string output);                                // status --porcelain=v2 --branch -z -uall
    IReadOnlyDictionary<string, LineStat> ParseNumstat(string output);      // diff --numstat -z -M，键为新路径
    IReadOnlyList<StatusEntry> ParseNameStatus(string output);              // diff --name-status -z -M
    IReadOnlyList<CommitNode> ParseCommits(string output);                  // --format=%H%x00%P%x00%ct%x00%s%x00
}
static class DiffParser { FileDiff Parse(string path, string diffText, bool truncated); }
```

- `Branch` 去掉 `refs/heads/`；`(detached)` 与 `(initial)` 记为 null
- 状态行：`?`→Untracked，`u`→Conflicted，`2`→Renamed（下一个 NUL 段是原路径），`1` 按 XY：含 `A`→Added，含 `D`→Deleted，否则 Modified

- [ ] **Step 1: 写失败测试**（输入用 `\0` 拼接的字面量），用例与断言：
  - `WorktreeList_ParsesMainDetachedBarePrunable`：4 条，分支名 `feat/login`，各布尔位正确
  - `Status_ParsesAllEntryKinds`：含 `# branch.head main`、普通改动、重命名（`OldPath=="a b.txt"`）、`u`、`? 中文 文件.txt`
  - `Numstat_ParsesRenameAndBinary`：`-\t-\tx.png` → `IsBinary`；重命名格式 `3\t1\t\0old\0new\0` 键为 `new`
  - `NameStatus_ParsesRenameScore`：`R087\0old\0new\0` → Renamed
  - `Commits_ParsesMergeParents`：两个父提交
  - `Diff_NumbersLines`：`@@ -1,3 +1,4 @@` 下上下文行号 (1,1)，删除行 NewNumber 为 null，新增行 OldNumber 为 null
  - `Diff_Binary`：含 `Binary files ... differ` → `IsBinary`，无 hunk
  - `Diff_IgnoresNoNewlineMarker`：`\ No newline at end of file` 不产生行
- [ ] **Step 2:** `dotnet test --project tests/GitWorktreeMonitor.Git.Tests` → 编译失败
- [ ] **Step 3:** 实现两个静态类
- [ ] **Step 4:** 同命令 → 全部通过
- [ ] **Step 5:** Commit `feat: add git output and diff parsers`

### Task 3: GitRunner 与 RepositoryReader

**Files:** Create `Git/GitRunner.cs`, `Git/PathIds.cs`, `Git/RepositoryReader.cs`, `tests/Shared/TestRepo.cs`；Test `Git.Tests/RepositoryReaderTests.cs`

**Interfaces — Consumes:** Task 2 全部。**Produces:**

```csharp
record GitResult(int ExitCode, string StdOut, string StdErr, bool Truncated);
class GitException(string message) : Exception(message);
class GitRunner(TimeSpan? timeout = null, int maxConcurrency = 4) {   // 默认超时 20 s
    Task<GitResult> RunAsync(string workingDirectory, IReadOnlyList<string> args, CancellationToken ct = default, int? maxOutputChars = null);
    Task<string> RunCheckedAsync(string workingDirectory, IReadOnlyList<string> args, CancellationToken ct = default); // 非 0 抛 GitException
}
static class PathIds { string Normalize(string path); string For(string path); }  // SHA256 前 12 位十六进制；Windows 忽略大小写
record RepositoryLocation(string CommonDir, string MainPath);
class RepositoryReader(GitRunner git) {
    Task<RepositoryLocation?> LocateAsync(string path, CancellationToken ct = default);   // 非仓库/裸仓库/不存在 → null
    Task<IReadOnlyList<WorktreeEntry>> ListWorktreesAsync(string repoPath, CancellationToken ct = default); // 过滤 bare
    Task<string?> ResolveBaseBranchAsync(string repoPath, string? preferred, CancellationToken ct = default); // preferred→origin/HEAD→main→master
    Task<WorktreeSnapshot> ReadWorktreeAsync(WorktreeEntry entry, bool isMain, string? baseBranch,
        IReadOnlyList<string> allWorktreePaths, CancellationToken ct = default);   // 不抛异常，失败写入 Error/IsMissing
    Task<IReadOnlyList<CommitNode>> ReadFirstParentGraphAsync(string repoPath, IReadOnlyList<string> tips, int max = 2000, CancellationToken ct = default);
    Task<string?> ResolveCommitAsync(string repoPath, string reference, CancellationToken ct = default);
    Task<FileDiff> ReadDiffAsync(string worktreePath, FileChange change, DiffScope scope, string? baseBranch, CancellationToken ct = default);
}
```

- `SinceBase` = merge-base(base, HEAD) 到工作区，加未跟踪文件；无基准时为空列表，`Ahead/Behind` 为 null
- `Fingerprint` = `"{Kind}:{长度}:{LastWriteTimeUtc.Ticks}"`，文件不存在时 `"{Kind}:-"`
- `LastActivity` = max(改动文件 mtime, HEAD 提交时间)
- 位于其他 worktree 目录下的状态条目排除
- 未跟踪文件 diff：`diff --no-index -- /dev/null <path>`（退出码 1 视为成功）
- `TestRepo`：`static Task<TestRepo> CreateAsync(bool initialCommit = true)`、`string Root`、`Write(rel, text, root?)`、`Task CommitAllAsync(msg, root?)`、`Task<string> AddWorktreeAsync(name, branch)`、`Task GitAsync(string cwd, params string[] args)`、`Dispose()`（清只读属性后删目录）；仓库内固定 `user.name/email` 为测试值、初始分支 `main`

- [ ] **Step 1: 写失败测试** `RepositoryReaderTests`：
  - `Locate_FromLinkedWorktree_ResolvesSameCommonDir`
  - `Read_ReportsUntrackedRenamedAndChinesePaths`：新文件 `目录 a/新 文件.txt`（2 行）→ Untracked、`Added==2`
  - `Read_AheadBehindAndSinceBase`：分支提交 1 次、main 再提交 1 次 → `Ahead==1, Behind==1`，`Uncommitted` 空而 `SinceBase` 含该文件
  - `Read_NestedWorktreeExcludedFromParent`：在 `.claude/worktrees/x` 建 worktree → 主 worktree `Uncommitted` 为空
  - `Read_Detached` → `Branch==null`
  - `MissingWorktree_IsFlagged_OthersStillRead`：删掉目录 → `IsMissing`，主 worktree 正常
  - `UnbornHead_ListsUntracked`
  - `HugeUntracked_IsCapped`：写 2005 个文件 → `Uncommitted.Count==2000, OmittedFiles==5`
  - `Diff_UntrackedAndTruncated`：新文件全为 Added 行；600 KB 改动 → `IsTruncated`
  - `Read_DoesNotRewriteIndex`：读取前后 `.git/index` 的 mtime 与内容哈希不变
- [ ] **Step 2:** 运行 → 失败　**Step 3:** 实现　**Step 4:** 运行 → 通过
- [ ] **Step 5:** Commit `feat: read repository and worktree state`

### Task 4: 分叉点树构建

**Files:** Create `Core/Monitoring/TopologyBuilder.cs`；Test `Core.Tests/TopologyBuilderTests.cs`

**Interfaces — Produces:** `record TopologyTip(string Sha, string? WorktreeId, bool IsBase);`、`static class TopologyBuilder { Topology Build(IReadOnlyList<CommitNode> commits, IReadOnlyList<TopologyTip> tips); }`

算法：从每个 tip 沿第一父提交走到图中没有为止，得到森林（父=第一父提交）。只保留 tip 与有 ≥2 个已访问子节点的提交，其余链压缩；`CommitsFromParent` 为到保留父节点的边数（根为 0）。含 base tip 的那棵树，从根到 base tip 的路径标 `IsOnTrunk`；其他树的 tip 进 `UnrelatedWorktreeIds`（无 base 时所有树都进 `Roots`）。`MergedFrom` = 本节点及其被压缩段内提交的第二父提交中、属于已访问集合者。

- [ ] **Step 1: 写失败测试**（手工构造提交链）：
  - `NestedForks`：spec 示例图 → 根为主干分叉点，共享节点下有两个子节点，各边提交数 3/1/1/2，主干仅根到 base
  - `SameHead_SharesNode`：两个 worktree 同一 sha → 一个节点两个 Id
  - `BaseWithoutWorktree_StillShown`
  - `BranchAtOlderBaseCommit`：落后分支落在主干上且 `IsOnTrunk`
  - `Merge_RecordsMergedFrom`
  - `UnrelatedHistory_Listed`
  - `NoBase_AllRoots`
- [ ] **Step 2–4:** 运行失败 → 实现 → 运行通过
- [ ] **Step 5:** Commit `feat: build worktree fork tree`

### Task 5: 时间线、冲突与提醒判定

**Files:** Create `Core/Monitoring/{SnapshotDiffer,ConflictDetector,AlertEngine}.cs`；Test 同名 `*Tests.cs`

**Interfaces — Produces:**

```csharp
static class SnapshotDiffer { IReadOnlyList<ActivityEntry> Diff(RepositorySnapshot? previous, RepositorySnapshot current, DateTimeOffset now); }
static class ConflictDetector { IReadOnlyList<Overlap> Find(IReadOnlyList<WorktreeSnapshot> worktrees); }  // Uncommitted ∪ SinceBase，按路径排序
class AlertEngine { IReadOnlyList<Alert> Evaluate(RepositorySnapshot? previous, RepositorySnapshot current,
    IReadOnlyList<ActivityEntry> entries, TimeSpan idleAfter, DateTimeOffset now); }
```

- HEAD 变化且分支不变：新提交时间 ≥ 旧提交时间 → `Committed`，否则 `HeadMoved`；`Detail` = `"{sha7} {subject}"`
- 分支变化 → 只记 `BranchSwitched`
- HEAD 变化的这一轮不记 `FileReverted`
- 缺失或带 `Error` 的 worktree 本轮不产生文件事件
- `Alert.Key`：`commit:{wt}:{sha}`、`overlap:{repo}:{path}:{排序后的ids}`、`idle:{wt}:{lastActivity.Ticks}`
- 静默提醒仅在本进程见过该 worktree 活动后启用，每轮只发一次

- [ ] **Step 1: 写失败测试**：`FirstSnapshot_NoEntries`、`NewThenModifiedThenReverted`、`Commit_RecordsCommittedWithoutReverted`、`Reset_RecordsHeadMoved`、`BranchSwitch`、`WorktreeAddedAndRemoved`、`ErrorSnapshot_NoFileEntries`；`Overlap_TwoWorktrees`、`Overlap_SameWorktreeInBothListsCountsOnce`；`Alert_NewCommit`、`Alert_NewOverlapOnlyOnce`、`Alert_IdleOncePerBurst`（5 分钟时发一次，6 分钟不再发，新活动后可再发）、`Alert_NoIdleAtStartup`
- [ ] **Step 2–4:** 失败 → 实现 → 通过
- [ ] **Step 5:** Commit `feat: derive activity, overlaps and alerts`

### Task 6: 持久化

**Files:** Create `Core/Storage/{ConfigStore,TimelineStore}.cs`；Test `Core.Tests/StorageTests.cs`

**Interfaces — Produces:**

```csharp
record MonitorConfig(List<RepositoryConfig> Repositories, MonitorSettings Settings);
class ConfigStore(string dataDirectory) { MonitorConfig Load(); void Save(MonitorConfig config); }          // config.json
class TimelineStore(string dataDirectory) {                                                                   // timeline/{repoId}.jsonl
    IReadOnlyList<ActivityEntry> Append(string repositoryId, IReadOnlyList<ActivityEntry> entries); // 返回落库后的条目
    IReadOnlyList<ActivityEntry> Read(string repositoryId, int limit);                             // 新的在前
    void Delete(string repositoryId); }
```

- 保存先写临时文件再替换；线程安全
- 合并：同 worktree+path 的 `FileChanged/FileModified`，与该文件上一条间隔 <30 s 且上一条也是这两类 → 沿用旧 `Id` 与 `Kind`，更新 `Time`

- [ ] **Step 1: 写失败测试**：`Config_RoundTrips`、`Config_Corrupt_RenamedToBadAndDefault`、`Timeline_MergesWithin30s`、`Timeline_SeparatesAfter30s`、`Timeline_KeepsLatest2000`、`Timeline_SkipsCorruptLine`、`Timeline_SurvivesReload`
- [ ] **Step 2–4:** 失败 → 实现 → 通过
- [ ] **Step 5:** Commit `feat: persist config and timeline`

### Task 7: 监听、刷新调度与 MonitorService

**Files:** Create `Core/Monitoring/{Debouncer,WorktreeRouter,ChangeWatcher,RepositoryMonitor,MonitorService,EventBroadcaster}.cs`, `Core/MonitorOptions.cs`, `Core/ServiceCollectionExtensions.cs`；Test `Core.Tests/{DebouncerTests,WorktreeRouterTests,MonitorServiceTests}.cs`

**Interfaces — Consumes:** Task 3–6。**Produces:**

```csharp
class MonitorOptions { string DataDirectory /* %LOCALAPPDATA%\GitWorktreeMonitor */; TimeSpan PollInterval = 5s, Quiet = 500ms, MaxDelay = 2s, ActiveWindow = 2min; }
class Debouncer(TimeSpan quiet, TimeSpan maxDelay, Func<Task> action, TimeProvider time) : IDisposable { void Signal(); }
static class WorktreeRouter { string? Resolve(string changedPath, IReadOnlyList<(string Id, string Path)> worktrees); } // 最深匹配
static IServiceCollection AddWorktreeMonitor(this IServiceCollection services, Action<MonitorOptions>? configure = null);
// MonitorService : BackgroundService, IMonitorService
```

- `ChangeWatcher`：`InternalBufferSize` 64 KB；忽略路径段 `node_modules`、`bin`、`obj` 及 `.git/objects`；`Error` 事件触发整仓刷新
- `RepositoryMonitor`：每仓库一把异步锁（刷新串行）；工作区事件只重读对应 worktree，common dir 事件与轮询重读全部；任一 HEAD/基准变化时重算 Topology
- 快照与上一份内容相同时不广播
- 订阅者各用有界 Channel（1000）；溢出时丢弃积压并补发一个 `Synchronized`
- `SetBaseBranchAsync` 后重置基线（不产生时间线条目）

- [ ] **Step 1: 写失败测试**：
  - `Debouncer_CoalescesBursts`、`Debouncer_FiresByMaxDelayUnderContinuousSignals`（用 `FakeTimeProvider`，包 `Microsoft.Extensions.TimeProvider.Testing` 11.0.0）
  - `Router_PrefersNestedWorktree`、`Router_DoesNotMatchSiblingPrefix`（`repo` 不匹配 `repo-2`）
  - `Add_InvalidPath_Throws`（不存在、普通目录、裸仓库；配置不变）
  - `Add_ViaTwoWorktreePaths_Deduplicates`
  - `Subscribe_StartsWithSynchronized`
  - `FileWrite_PublishesUpdateAndActivity`：写文件后 5 s 内收到两类事件
  - `NewWorktree_IsDiscovered`
  - `GetDiff_PathNotInChanges_ReturnsNull`（含 `../` 与绝对路径）
  - `Restart_RestoresRepositories`
- [ ] **Step 2–4:** 失败 → 实现 → 通过
- [ ] **Step 5:** Commit `feat: watch repositories and publish monitor events`

### Task 8: Server API、SSE 与安全

**Files:** Create `Server/Program.cs`, `Server/Api/{Endpoints,EventStream,LocalRequestGuard}.cs`, 占位 `wwwroot/index.html`；Test `Server.Tests/ApiTests.cs`

**Interfaces — Consumes:** `IMonitorService`、`AddWorktreeMonitor`。**Produces**（JSON camelCase，枚举为 camelCase 字符串）：

| 方法与路径 | 请求 → 响应 |
|---|---|
| `GET /api/repos` | → `RepositorySnapshot[]` |
| `POST /api/repos` | `{path}` → 201；`MonitorException` → 400 `{error}` |
| `DELETE /api/repos/{id}` | 204 / 404 |
| `PATCH /api/repos/{id}` | `{baseBranch}` → 200 / 404 |
| `GET /api/repos/{id}/timeline?limit=` | → `ActivityEntry[]`，limit 钳到 1–2000 |
| `GET /api/worktrees/{id}/diff?path=&scope=` | → `FileDiff` / 404 |
| `GET` / `PUT /api/settings` | `MonitorSettings`；`idleMinutes` 须 1–240，否则 400（spec 的阈值可配所需） |
| `GET /api/events` | SSE，事件名 `sync`、`repository`、`removed`、`activity`、`alert` |

- 启动参数 `--port`、`--no-browser`、`--data-dir`；启动后打印地址并打开浏览器；端口占用时打印中文提示并以非 0 退出
- `LocalRequestGuard`：Host 名非 `127.0.0.1`/`localhost` → 403；非 GET/HEAD 且带 `Origin` 与本请求源不同 → 403
- SSE 在 `ApplicationStopping` 时结束；静态文件经 `ManifestEmbeddedFileProvider`，响应 `Cache-Control: no-cache` 与 `Content-Security-Policy: default-src 'self'`

- [ ] **Step 1: 写失败测试**（`WebApplicationFactory<Program>`，临时数据目录）：`AddListRemove`、`Add_Invalid_Returns400WithError`、`ForeignHost_Returns403`、`CrossOriginPost_Returns403`、`Diff_UnknownPath_Returns404`、`Settings_OutOfRange_Returns400`、`Events_FirstIsSync`、`Root_ServesIndex`
- [ ] **Step 2–4:** 失败 → 实现 → 通过
- [ ] **Step 5:** Commit `feat: expose monitor over local HTTP and SSE`

### Task 9: 网页界面

**Files:** Create `wwwroot/{index.html,styles.css,app.js,api.js,views.js,diff.js,topology.js,notify.js}`

**Interfaces — Consumes:** Task 8 的 API 与事件。模块导出：`api.js`（各接口函数、`connectEvents(handlers)`）；`app.js`（唯一状态与渲染调度）；`views.js`（`renderSidebar/Cards/Files/Timeline(container, state, actions)`）；`diff.js`（`renderDiff(container, fileDiff)`）；`topology.js`（`renderTopology(container, repo, onSelect)`）；`notify.js`（`handleAlert(alert)`、`loadPrefs/savePrefs`）。

- 布局按 spec 三栏；窄于 1100 px 时时间线下移
- 侧栏：仓库列表带重叠数徽标、添加（输入框+错误提示）、移除（确认框）、基准分支输入、静默分钟数
- 卡片：分支、文件数、`+/-`、`↑↓`、相对时间（每秒刷新）、活跃点、缺失/错误态、省略文件数
- 中部标签页“卡片 | 关系图”；点节点或卡片选中 worktree
- 文件列表：“未提交 | 相对基准”切换（无基准时隐藏后者），重叠文件标 ⚠ 并列出另一方分支名
- diff：行号、增删着色、二进制/截断提示；仅当所选文件 `fingerprint` 或范围变化时重新请求，保持滚动位置
- 关系图：嵌套列表 + CSS 连线；主干节点不缩进、base HEAD 在最上；分叉点显示短 sha 与提交数；`MergedFrom` 用虚线框“合并自 xxx”
- 时间线：新的在前，按条目 `id` 去重替换
- 通知：开关三类（localStorage）；用户点按钮后才请求权限；`tag = alert.key`；权限被拒时页面内说明
- SSE 断开时顶部显示“连接已断开，正在重连”

- [ ] **Step 1:** 实现页面
- [ ] **Step 2: 浏览器验证**：用 `TestRepo` 式脚本在 scratchpad 建两个仓库与多个 worktree 并模拟改动，逐项核对上面清单；控制台无错误；文件名 `<img src=x>.txt` 的等价合法名原样显示（Windows 用 `a&amp;b.txt`）
- [ ] **Step 3:** Commit `feat: add web dashboard`

### Task 10: README、发布与端到端验证

**Files:** Create `README.md`

- [ ] **Step 1:** README（中文）：用途、运行、参数、发布命令、数据目录、只读保证、已知限制
- [ ] **Step 2:** `dotnet test` → 全部通过
- [ ] **Step 3:** `dotnet publish src/GitWorktreeMonitor.Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`，在另一目录运行 exe → 页面与 API 正常
- [ ] **Step 4:** 监控运行时连续提交 100 次 → 无 `index.lock` 错误；改文件到页面更新约 2 s 内；空闲 1 分钟记录 CPU 时间增量
- [ ] **Step 5:** 关系图与 `git log --graph --all --oneline` 对照一致
- [ ] **Step 6:** Commit `docs: add readme`
