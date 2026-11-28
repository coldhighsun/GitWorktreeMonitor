# Git Worktree Monitor 设计与实施计划

## Context（背景与意图）

用 AI 开发时会同时开多个 git worktree，需要一个本地小工具实时看到每个 worktree 在发生什么，
离开一会儿回来也能看懂过程，并提前发现多个 worktree 之间的合并风险。
`C:\Workspace\GitWorktreeMonitor` 目前是空目录（尚未 git init），全部从零开始。
环境：git 2.56、.NET 10/11 SDK、Node 26。
目标框架按你的要求用 **.NET 11**，代码分层拆分，为将来可能添加的客户端界面预留。

## 目标 / 非目标 / 反目标

**目标（你已确认）**
- 本地网页面板，监控**多个仓库**及其全部 worktree
- 基础状态：分支、改动文件、+/- 行数、领先/落后提交数、最后活动时间
- 实时 diff、活动时间线、跨 worktree 冲突预警、浏览器通知
- worktree 分叉点树形关系图

**非目标**：识别是哪个 AI/进程在改；任何 git 写操作（提交、合并、删除 worktree）；远程访问、多用户、账号。

**反目标（出现即算失败）**
- 干扰正在工作的 AI（抢 `index.lock`、改动仓库内容）
- 页面信息明显滞后（目标：改动后约 2 秒内反映）
- 监控本身占用大量 CPU

## 方案选择

| 方案 | 取舍 |
|---|---|
| **.NET 11 + 免构建原生前端（已选）** | 一条 `dotnet run` 启动，可发布单 exe，依赖最少；界面变复杂后手写 JS 维护性较弱 |
| .NET + Vue/Vite | 组件化好扩展；两套构建链 |
| Node/TypeScript | 单一语言；需 Node 运行时，依赖树大 |

## 界面

```
┌ 仓库 ──────┬ Worktrees ─────────────────────────────┬ 时间线 ─────────┐
│ ▸ RepoA ⚠2 │ [feat/login ● 活跃]  [fix/crash 空闲]  │ 14:32 login     │
│   RepoB    │  5 文件 +120 -34      1 文件 +3 -1     │   改 Auth.cs    │
│ + 添加仓库 │  ↑2 ↓0  3 秒前        ↑0 ↓4  12 分钟前 │ 14:30 crash     │
│            ├────────────────────────────────────────┤   新提交 a1b2c  │
│            │ 文件列表 [未提交|相对基准] │ diff 视图 │                 │
│            │ ⚠ Auth.cs (也被 fix/crash 修改)        │                 │
└────────────┴────────────────────────────────────────┴─────────────────┘
```

## 行为设计（以下细节是我的决定，审阅时可改）

**仓库与配置**
- 页面里输入路径添加仓库；填任意一个 worktree 路径都行，按 git common dir 去重
- 配置存 `%LOCALAPPDATA%\GitWorktreeMonitor\config.json`（仓库列表、基准分支、空闲阈值）
- 基准分支自动探测：`origin/HEAD` → `main` → `master`，每个仓库可改；找不到时隐藏领先/落后与“相对基准”视图

**状态与 diff**
- 两个视图：“未提交”（相对 HEAD）与“相对基准”（merge-base 到工作区）。AI 频繁提交时只看未提交会变空
- 未跟踪文件计入列表与行数；二进制只标记；单文件 diff 超过 500 KB 截断
- 支持 detached HEAD、重命名、合并冲突中的文件；目录丢失的 worktree 标为“缺失”；裸仓库条目跳过
- 嵌套在主 worktree 内的 worktree（如 `.claude/worktrees/*`）：从父级状态中排除，文件事件归给最深层的那个
- 活跃 = 最近 2 分钟内有变化；启动时最后活动时间取改动文件 mtime 与 HEAD 提交时间的最大值

**关系图（分叉点树形图，已确认）**
- 中间区域用标签页切换“卡片 | 关系图”，每个仓库一张；点 worktree 节点切到它的文件与 diff

```
main (主目录)
│
├─◇ a1b2c3  main 之后又前进 4 个提交
│  ├─◇ 9f8e7d  共享 2 个提交
│  │  ├─● feat/login     独有 3  ●活跃
│  │  └─● feat/login-ui  独有 1
│  └─● fix/crash         独有 1
│
└─● docs/readme          独有 2
```

- 依据提交历史推算（git 不记录 worktree 从哪个创建）：沿各 HEAD 与基准分支的 first-parent 链求出树，只保留 HEAD 和分叉点，边上标提交数
- 合并提交的第二父提交若在图内，用虚线标出“合并自”
- 同一提交上的多个 worktree 合在一个节点；基准分支即使没有 worktree 也显示
- 最多回溯 2000 个提交，超出范围或无共同历史的分支单独列出并注明
- 任一 HEAD 或基准分支变化时重算；未提交改动只体现在节点徽标上

**变化检测**
- 每个 worktree 与 git common dir 各挂 `FileSystemWatcher`；忽略 `node_modules`、`bin`、`obj` 事件
- 防抖 500 ms，持续写入时最长 2 s 必刷新一次；监听缓冲区溢出时全量刷新
- 每 5 s 轮询兜底（含 `git worktree list`，发现新增/删除）；同一 worktree 不并发刷新，git 进程总并发设上限

**git 调用（只读）**
- 环境变量 `GIT_OPTIONAL_LOCKS=0`、`LC_ALL=C`；参数 `-c core.fsmonitor=false -c core.quotepath=false`
- `worktree list --porcelain -z`、`status --porcelain=v2 --branch -z -uall`、`diff --numstat -z`、`rev-list --left-right --count`
- diff 一律带 `--no-ext-diff --no-textconv`；用 `ProcessStartInfo.ArgumentList` 传参，带超时

**时间线**
- 由前后两次快照对比得出：文件新改动/再次修改/撤销、新提交、切换分支、worktree 增删（用 mtime+大小识别再次修改）
- 同一文件 30 s 内的连续修改合并为一条；首次扫描只建基线
- 按仓库存为 JSON Lines，保留最近 2000 条；工具未运行期间的过程不补记

**冲突预警**
- 同一仓库内同一相对路径被 ≥2 个 worktree 改动（未提交 + 相对基准已提交）即标记
- 仅文件级提示，不做试合并（会向仓库写对象，违反只读）

**通知**
- 三类：新提交、新出现的重叠文件、活跃后静默超过阈值（默认 5 分钟，每轮活动只提醒一次）
- 浏览器 Notification API，需页面开着；用 `tag` 避免多标签页重复；各类可单独开关

**安全**
- 只监听 `127.0.0.1`；校验 `Host` 头，写接口另校验 `Origin`
- diff 接口只接受 worktree ID 和当前改动列表内的路径
- 前端用 `textContent` 渲染文件名与代码

## 结构

### 分层拆分（为将来的客户端界面预留）

所有项目目标框架 `net11.0`，在 `Directory.Build.props` 统一设置；`global.json` 固定 11.0 SDK。

```
GitWorktreeMonitor.slnx
Directory.Build.props, Directory.Packages.props, global.json
src/
  GitWorktreeMonitor.Contracts/   纯数据：快照、diff、时间线、提醒、配置、事件类型；
                                  IMonitorService（查询 / 仓库管理 / 订阅事件）。无任何依赖
  GitWorktreeMonitor.Git/         GitRunner, 输出解析器（纯函数）, WorktreeReader, DiffParser
  GitWorktreeMonitor.Core/        实现 IMonitorService；Monitoring/（RepoMonitor, ChangeWatcher,
                                  SnapshotDiffer, ConflictDetector, AlertEngine,
                                  TopologyBuilder）, Storage/
                                  （ConfigStore, TimelineStore）, AddWorktreeMonitor() 注册扩展
  GitWorktreeMonitor.Server/      仅宿主：Program.cs（--port 默认 5199、--no-browser）,
                                  Api/（Endpoints, SSE, 安全校验）, wwwroot/（嵌入资源）
tests/
  GitWorktreeMonitor.Git.Tests/  .Core.Tests/  .Server.Tests/   xUnit
README.md, .gitignore
```

依赖方向（单向）：`Server → Core → Git → Contracts`。

- **业务逻辑都不放在界面层**：冲突检测、时间线、提醒判定（含静默阈值与去重）在 Core，diff 在后端解析成结构化的块和行；网页只负责展示
- Core 不引用 ASP.NET，只用 `Microsoft.Extensions` 的 Hosting / Logging 抽象
- 将来的客户端有两条路：进程内直接引用 Core 使用 `IMonitorService`；或引用 Contracts，通过 HTTP/SSE 连接 Server
- 本期**不**创建客户端项目或远程客户端 SDK

API：`GET/POST/DELETE /api/repos`、`PATCH /api/repos/{id}`、`GET /api/repos/{id}/timeline`、
`GET /api/worktrees/{id}/diff?path=&scope=`、`GET /api/events`
（`TypedResults.ServerSentEvents`：连接时发全量状态，之后推仓库快照、活动与提醒事件；断线重连即重新同步）。

静态文件用 `ManifestEmbeddedFileProvider` 嵌入，便于单 exe 发布。运行时代码只用微软官方包，前端无 npm 依赖。
界面语言为中文，支持浅色/深色（跟随系统）。

## 实施步骤

1. `git init`（分支 `main`），把本设计保存到 `docs/superpowers/specs/2026-11-28-worktree-monitor-design.md` 并提交，用 `superpowers:writing-plans` 细化任务
2. 四层项目骨架与 Contracts；`GitRunner`、解析器与 diff 解析（测试先行）
3. 快照读取、基准分支、嵌套 worktree 处理
4. Core：快照对比（时间线）、冲突检测、提醒判定、分叉树构建（测试先行），持久化
5. Core：文件监听、防抖、轮询，组装 `IMonitorService`
6. Server：HTTP API 与 SSE、安全校验
7. 前端：仓库栏、卡片、关系图、文件列表与 diff、时间线、通知展示
8. README、单文件发布、端到端验证

## 验证

- `dotnet test`：解析器单元测试；在临时目录建真实仓库 + worktree 的集成测试
  （未跟踪/重命名/中文与空格路径/detached/嵌套 worktree/增删 worktree/重叠检测/分叉树（嵌套分叉、合并提交、同一 HEAD、无共同历史）/非法 diff 路径与 Host 被拒）
- `dotnet run --project src/GitWorktreeMonitor.Server`，用脚本在临时仓库里模拟 AI 改文件、提交、新建 worktree，
  在内置浏览器确认约 2 秒内更新、diff、时间线、冲突标记、关系图（与 `git log --graph` 对照）
- 确认监控期间连续执行 `git commit` 无 `index.lock` 报错，空闲时 CPU 接近 0
- 检查项目引用：Contracts 无依赖，Core 不引用 ASP.NET
- `dotnet publish src/GitWorktreeMonitor.Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true` 后单独运行 exe 页面正常
