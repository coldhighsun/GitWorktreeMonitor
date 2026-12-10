<div align="center">

# Git Worktree Monitor

[![CI](https://github.com/coldhighsun/GitWorktreeMonitor/actions/workflows/ci.yml/badge.svg)](https://github.com/coldhighsun/GitWorktreeMonitor/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/coldhighsun/GitWorktreeMonitor?sort=semver)](https://github.com/coldhighsun/GitWorktreeMonitor/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/coldhighsun/GitWorktreeMonitor/total)](https://github.com/coldhighsun/GitWorktreeMonitor/releases)
[![Open Issues](https://img.shields.io/github/issues/coldhighsun/GitWorktreeMonitor)](https://github.com/coldhighsun/GitWorktreeMonitor/issues)
[![Open PRs](https://img.shields.io/github/issues-pr/coldhighsun/GitWorktreeMonitor)](https://github.com/coldhighsun/GitWorktreeMonitor/pulls)
[![Last Commit](https://img.shields.io/github/last-commit/coldhighsun/GitWorktreeMonitor)](https://github.com/coldhighsun/GitWorktreeMonitor/commits/main)
[![GitHub Stars](https://img.shields.io/github/stars/coldhighsun/GitWorktreeMonitor?style=flat)](https://github.com/coldhighsun/GitWorktreeMonitor/stargazers)
[![License: MIT](https://img.shields.io/github/license/coldhighsun/GitWorktreeMonitor)](LICENSE)
[![.NET 11](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download)
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-lightgrey)](#)

[English](README.md) | 简体中文 | [繁體中文](README.zh-TW.md)
</div>

---

**在一个桌面窗口里，实时查看每个 AI 在每个 git worktree 里做了什么。**

当多个 AI（或你自己）在并行的 git worktree 里开发时，很难知道谁改了什么、谁落后了、谁快要冲突了。Git Worktree Monitor 是一款原生桌面应用（Avalonia），支持 Windows、Linux、macOS，监视你仓库的所有 worktree，展示分支、diff、同步状态和重叠改动。它只读取，不会往你的仓库写任何东西。

<p align="center">
  <a href="docs/images/zh-CN/main.png"><img src="docs/images/zh-CN/main.png" alt="worktree 列表与实时 diff" width="49%" /></a>
  <a href="docs/images/zh-CN/graph.png"><img src="docs/images/zh-CN/graph.png" alt="关系图" width="49%" /></a>
</p>

## 亮点

- **自动发现**：添加一次仓库，所有 worktree 自动找到，新增和删除实时显示
- **状态一目了然**：分支、变更文件、增删行数、领先和落后的提交数、最近活动时间
- **实时 diff**：“未提交”或“相对基准分支”，统一或并排显示，文件列表可筛选（树形或平铺）
- **关系图**：以基准分支为轴，每个 worktree 一条泳道，显示它从哪里分出、是否同步、能否快进、需要变基还是已落后
- **重叠预警**：提示条列出被多个 worktree 同时修改的文件（同一行、同一文件、未逐行比较），点击即可跳转；另有活动时间线和通知
- **只读**：不执行任何会写入仓库的 git 命令
- **三种界面语言、两种主题**：简体中文、繁体中文、English；浅色、深色或跟随系统

## 安装与运行

需要已安装 git。

**下载**（无需 .NET），从 [GitHub Releases](https://github.com/coldhighsun/GitWorktreeMonitor/releases) 获取：

- macOS：`git-worktree-monitor-desktop-*-osx-arm64.dmg`（Apple 芯片）或 `-osx-x64.dmg`（Intel）。打开后把应用拖到“应用程序”。应用只做了临时签名、未经公证，首次打开请右键 → 打开，或运行 `xattr -dr com.apple.quarantine "/Applications/Git Worktree Monitor.app"`
- Windows 和 Linux：下载 win/linux 对应的 `git-worktree-monitor-desktop-*`（x64 和 arm64），解压后运行

**从源码运行**（需要 .NET 11 SDK）：

```powershell
git clone https://github.com/coldhighsun/GitWorktreeMonitor.git
cd GitWorktreeMonitor
dotnet run --project src/GitWorktreeMonitor.Desktop
```

选项（`dotnet run` 时放在 `--` 之后）：`--data-dir <目录>` 指定配置与时间线目录（默认 `%LOCALAPPDATA%\GitWorktreeMonitor`），`--no-update-check`。

## 使用

1. 点“添加仓库”（或把文件夹拖到窗口上），填入仓库或其任一 worktree 的路径。
2. 在列表中选一个 worktree 查看变更文件和 diff；**关系图**显示沿基准分支的泳道，**活动**显示时间线。
3. worktree 的 `⋯` 菜单可复制路径、在文件管理器或终端中打开；顶部的分支标签用来设置基准分支。
4. **设置**里有语言、主题、监控选项和通知。

## 桌面端特性

- 语言和主题在设置中切换（首次跟随系统语言），两项选择都记在数据目录的 `ui.json` 中
- Windows 和 macOS：托盘图标在同一行被多处修改时显示红点，关闭窗口时程序留在托盘（可在设置中关闭；Linux 没有托盘，因为很多桌面环境缺少托盘宿主）。同一个数据目录只能被一个实例使用
- 通知：窗口在后台时使用系统通知（macOS `osascript`、Linux `notify-send`、Windows toast），否则在窗口内提示
- Linux 需要安装 `libnotify`（`notify-send`）以使用系统通知，并安装含中文的字体

## 打包成单文件

```powershell
dotnet publish src/GitWorktreeMonitor.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

目标机器仍需要 git。在 macOS 上，`build/macos/package.sh osx-arm64 1.2.3` 会生成应用包和 `.dmg`（需在 Mac 上运行）。版本号由 MinVer 从 git 标签生成。推送 `v1.2.3` 这样的标签会触发 CI，创建带便携版的 GitHub Release。

## 对仓库只读

本工具不执行任何会写入仓库的 git 命令：设置 `GIT_OPTIONAL_LOCKS=0`，关闭 fsmonitor 和自动刷新索引，diff 不调用外部程序。因此不会和正在工作的 AI 争抢 `index.lock`。

## 行为与限制

- 通过监视文件检测变化，轮询作为兜底（默认每 60 秒，可在**设置 → 监控**中调整，2 到 300 秒）
- 时间线只记录应用运行期间发生的变化，每个仓库保留最近 2000 条
- 活动视图可以只看某个 worktree、文件、提交或分支与 worktree 变化，也可按路径或 worktree 名中的文字筛选（选择的分组会被记住）。条目按天分组，“加载更早的记录”每次多取 300 条，最多保留的 2000 条
- 两个 worktree 改了同一个文件就算重叠。能逐行比较时（同一分叉点、文本文件、每个仓库最多 50 个重叠文件），改动在文件不同位置的只安静地显示、不发通知，只有改到相同或相邻的行才出现“同一行”警告和通知；否则按文件级别报告，这不代表一定会冲突
- git 不记录 worktree 是从哪里创建的，所以关系图根据每个分支的提交历史推算，最多回看 2000 个提交
- worktree 在其分支已合并进基准分支（创建后分支前进过、没有自己的提交、没有未提交改动、未锁定且近期不活跃），或目录已不存在时，会被标记为可清理。不识别 squash 和 rebase 合并。应用只提供可复制的命令，从不替你执行
- 每个 worktree 可以有自己的基准分支（详情头部的分支图标），适用于不是从仓库基准分支切出的 worktree。它的领先落后数、“相对基准分支”diff、重叠检查和清理提示都会用这个分支；留空则跟随仓库，分支不存在时回退到仓库的并标红。关系图仍以仓库的基准分支绘制，只给这类 worktree 加标注。基准不同的两个 worktree 很少能逐行比较，所以它们的重叠保持“未逐行比较”
- 与远端的差距（↑ 领先、↓ 落后于上游）按远程跟踪分支现状读取；应用从不执行 `git fetch`，所以新旧取决于你上次 fetch。它显示在 worktree 自己的上游上，基准分支是本地分支时也显示（`origin/...` 则不显示）
- 每个 worktree 最多列出 2000 个变更文件（先列已跟踪的改动）；超过 1 MB 的未跟踪文件不统计行数；单个文件的 diff 超过约 500,000 个字符会被截断
- 一次刷新中超过 20 个文件以相同方式变化时，时间线只记一条汇总；一次新增超过 5 个重叠只发一条通知
- 支持带多个 worktree 的裸仓库，裸仓库至少要有一个 worktree
- 默认忽略 `node_modules`、`bin`、`obj` 内的文件事件（轮询仍能发现 git 不忽略的改动）。**设置 → 监控**可添加其他目录名，每行一个，只支持纯名称，不支持路径或模式
- **设置 → 监控**还可设置 worktree 保持“活跃”的时长（默认 2 分钟）。仓库基准分支浮层里的复选框可静音该仓库的通知
- 在 Windows 上，被监视的 worktree 的上级目录可能无法重命名
- 应用无法判断是哪个 AI 或进程做了改动

## 代码结构

依赖单向：`Desktop → Core → Git → Contracts`。

| 项目 | 内容 |
|---|---|
| `GitWorktreeMonitor.Contracts` | 数据类型与 `IMonitorService`，无依赖 |
| `GitWorktreeMonitor.Git` | 运行 git 并解析输出 |
| `GitWorktreeMonitor.Core` | 监视、刷新、时间线、提醒、位置标尺、持久化 |
| `GitWorktreeMonitor.Desktop` | Avalonia 桌面应用，进程内使用 Core |

面向用户的文字以消息代码加参数（`UiText`）的形式从后端发出；译文在 `src/GitWorktreeMonitor.Desktop/Resources/i18n/*.json`。

## 测试

```powershell
dotnet test
```
