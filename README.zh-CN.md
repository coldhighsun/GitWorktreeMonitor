<div align="center">

# Git Worktree Monitor

[![CI](https://github.com/coldhighsun/GitWorktreeMonitor/actions/workflows/ci.yml/badge.svg)](https://github.com/coldhighsun/GitWorktreeMonitor/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/coldhighsun/GitWorktreeMonitor?sort=semver)](https://github.com/coldhighsun/GitWorktreeMonitor/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/coldhighsun/GitWorktreeMonitor/total)](https://github.com/coldhighsun/GitWorktreeMonitor/releases)
[![NuGet Downloads](https://img.shields.io/nuget/dt/GitWorktreeMonitor?logo=nuget)](https://www.nuget.org/packages/GitWorktreeMonitor)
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

**在一个浏览器页面里，实时查看每个 AI 在每个 git worktree 里做了什么。**

当多个 AI（或你自己）在并行的 git worktree 里开发时，很难知道谁改了什么、谁落后了、谁快要冲突了。Git Worktree Monitor 监视你仓库的所有 worktree，用一个本地网页展示分支、diff、同步状态和重叠改动。它只读取，不会往你的仓库写任何东西。

<p align="center">
  <a href="docs/images/zh-CN/main.png"><img src="docs/images/zh-CN/main.png" alt="卡片视图与实时 diff" width="49%" /></a>
  <a href="docs/images/zh-CN/graph.png"><img src="docs/images/zh-CN/graph.png" alt="位置标尺" width="49%" /></a>
</p>

## 功能亮点

- **自动发现**：添加一次仓库，所有 worktree 自动出现，新增和删除实时反映
- **状态一目了然**：分支、改动文件、增删行数、领先/落后提交数、最后活动时间
- **实时 diff**：分“未提交”和“相对基准分支”两种范围，文件列表宽度可调
- **位置标尺图**：基准分支为横轴，每个 worktree 一行，标出分叉位置和“已同步 / 可快进 / 需变基 / 落后”
- **重叠预警**：两个 worktree 改了同一个文件时提醒你，另有活动时间线和浏览器通知
- **只读且本地**：不运行任何会写入仓库的 git 命令，只监听 `127.0.0.1`
- **三种界面语言**：简体中文、繁体中文、英文

## 快速开始

需要先安装 git。任选一种方式获取：

**方式一：dotnet tool**（需要 .NET 11 SDK）

```powershell
dotnet tool install -g GitWorktreeMonitor
git-worktree-monitor
```

**方式二：便携包**（无需安装 .NET）：从 [GitHub Releases](https://github.com/coldhighsun/GitWorktreeMonitor/releases) 下载对应平台（win/linux/osx，x64 与 arm64）的压缩包，解压后运行 `git-worktree-monitor`。

**方式三：从源码运行**（需要 .NET 11 SDK）

```powershell
git clone https://github.com/coldhighsun/GitWorktreeMonitor.git
cd GitWorktreeMonitor
dotnet run --project src/GitWorktreeMonitor.Server
```

## 使用

1. 启动后自动打开 <http://127.0.0.1:5199>。
2. 在左侧“添加仓库”里输入仓库（或其任一 worktree）的路径，点“添加”。
3. 点选 worktree 卡片查看改动，切到“关系图”看位置标尺，需要提醒时开启浏览器通知。

命令行参数：

| 参数 | 说明 |
|---|---|
| `--port <端口>` | 监听端口，默认 5199 |
| `--no-browser` | 启动时不打开浏览器 |
| `--data-dir <目录>` | 配置与时间线目录，默认 `%LOCALAPPDATA%\GitWorktreeMonitor` |
| `-h`, `--help` | 显示帮助并退出 |
| `--version` | 显示版本号并退出 |

通过 `dotnet run` 传参时写在 `--` 之后，例如 `dotnet run --project src/GitWorktreeMonitor.Server -- --port 6000`。

## 小技巧

- 时间线栏：拖动左边缘调宽度，双击恢复默认；点 **»** 可收起到右侧
- 文件列表：拖动它与改动详情之间的分割线调宽度，双击恢复默认
- 左侧栏可收起为窄条，再点一下展开

## 界面语言

首次打开时跟随浏览器语言，可用侧栏顶部的 `简 | 繁 | EN` 切换，选择会被记住。
控制台提示跟随系统语言。git 或操作系统自身的报错原样显示。
旧版本记录的时间线条目保持中文。

## 打包为单个 exe

```powershell
dotnet publish src/GitWorktreeMonitor.Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

产物是 `publish/git-worktree-monitor.exe`，网页资源已嵌入。目标机器仍需安装 git。

版本号由 MinVer 根据 git tag 生成。推送形如 `v1.2.3` 的 tag 会触发 CI：通过 Trusted Publishing 发布到 nuget.org，并创建附带便携包的 GitHub Release。

## 对仓库只读

工具不执行任何会写仓库的 git 命令：设置 `GIT_OPTIONAL_LOCKS=0`，关闭 fsmonitor 与索引自动刷新，
diff 不运行外部程序。因此不会与正在工作的 AI 争抢 `index.lock`。

服务只监听 `127.0.0.1`，并拒绝其他 Host 与跨源写请求。

## 行为说明与限制

- 变化靠文件监听发现，另有轮询兜底（默认每 5 秒一次，可在“高级设置”里改为 2 到 300 秒）
- 时间线只记录工具运行期间的变化，每个仓库保留最近 2000 条
- 时间线可以只看某个 worktree、只看文件 / 提交 / 分支与 worktree 变化，也可以按路径或 worktree 名搜索（类别的选择会被记住）。记录按天分组，“加载更早的记录”每次多取 300 条，最多到保留的 2000 条
- 两个 worktree 改了同一个文件就算重叠。能逐行比较时（同一分叉点、文本文件，每个仓库最多分析 50 个重叠文件），改的是文件不同部分只在界面里淡色显示、不发通知；只有改了相同或相邻的行，才会出现“相同的行”警告并发通知。无法比较时按文件级处理，不代表一定会冲突
- git 不记录 worktree 是从哪里创建的，关系图依据各分支的提交历史推算，最多回溯 2000 个提交
- 当 worktree 的分支已合入基准分支（创建后动过、没有独有提交、没有未提交改动、未锁定且近期不活跃），或其目录已不存在时，会标为可清理。不检测 squash 和 rebase 合并。本工具只提供可复制的命令，从不执行
- 每个 worktree 可以单独设置基准分支（仓库设置下方的输入框），用于不是从仓库基准分支拉出来的 worktree。它的领先/落后、“相对基准分支”的 diff、重叠判断和清理建议都按这个分支计算；留空则重新跟随仓库，分支不存在时回退到仓库的基准并标红。关系图仍按仓库的基准分支绘制，只给这类 worktree 加标注。基准不同的两个 worktree 通常没法逐行比较，所以它们的重叠保持“未知”
- 与远端的差距（相对 upstream 的 ↑ 领先、↓ 落后）直接读取现有的远程跟踪分支；本工具从不执行 `git fetch`，所以只和你上次 fetch 的结果一样新。它显示在各 worktree 自己的 upstream 上，以及基准分支为本地分支时的基准分支上（基准为 `origin/...` 时不显示）
- 浏览器通知需要页面保持打开
- 每个 worktree 最多列出 2000 个改动文件（优先保留已跟踪的改动）；超过 1 MB 的未跟踪文件不统计行数；单文件 diff 超过约 50 万字符会截断
- 一次刷新中同类文件变化超过 20 个时，时间线只记一条汇总；一次出现超过 5 个新重叠时只发一条通知
- 支持“裸仓库 + 多个 worktree”的布局，裸仓库至少要有一个 worktree
- 默认忽略 `node_modules`、`bin`、`obj` 内的文件事件（轮询仍会发现其中未被 git 忽略的改动）。“高级设置”里可以另加目录名，每行一个；只支持单个目录名，不支持路径或通配符
- “高级设置”还能设置 worktree 多久内算“活跃”（默认 2 分钟）。仓库设置里的复选框可在当前浏览器中静音该仓库的通知
- Windows 上监控期间可能无法重命名包含某个 worktree 的上级目录
- 工具无法识别是哪个 AI 或进程做的改动

## 代码结构

依赖方向单向：`Server → Core → Git → Contracts`。

| 项目 | 内容 |
|---|---|
| `GitWorktreeMonitor.Contracts` | 数据类型与 `IMonitorService`，无依赖 |
| `GitWorktreeMonitor.Git` | 调用 git 并解析输出 |
| `GitWorktreeMonitor.Core` | 监听、刷新、时间线、预警、位置标尺、持久化 |
| `GitWorktreeMonitor.Server` | HTTP/SSE 接口与网页 |

界面文字在后端以“消息代码 + 参数”（`UiText`）发出，译文集中在
`src/GitWorktreeMonitor.Server/wwwroot/i18n.js`。

将来做客户端界面时，可以进程内引用 Core（`services.AddWorktreeMonitor()` 后使用 `IMonitorService`），
或引用 Contracts 通过 HTTP/SSE 连接服务。

## 测试

```powershell
dotnet test
```

网页界面的纯逻辑用 Node.js 自带的测试运行器测试（Node 20 及以上，无需安装任何包）：

```powershell
node --test
```
