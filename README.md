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

English | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md)

</div>

---

**See what every AI agent is doing in every git worktree, live, in one browser tab.**

When several AI agents (or you) work in parallel git worktrees, it is hard to know who changed what, who is behind, and who is about to collide. Git Worktree Monitor watches all worktrees of your repositories and shows branches, diffs, sync state and overlapping changes on a local web page. It only reads, and never writes to your repositories.

<p align="center">
  <a href="docs/images/en/main.png"><img src="docs/images/en/main.png" alt="Cards view with a live diff" width="49%" /></a>
  <a href="docs/images/en/graph.png"><img src="docs/images/en/graph.png" alt="Position ruler" width="49%" /></a>
</p>

## Highlights

- **Automatic discovery**: add a repository once; every worktree is found, and additions and removals show up live
- **At-a-glance status**: branch, changed files, added and removed lines, commits ahead and behind, time of last activity
- **Live diffs**: "uncommitted" or "against the base branch", with a resizable file list
- **Position ruler**: the base branch is the axis and each worktree a row showing where it forked and whether it is in sync, can fast-forward, needs a rebase or is behind
- **Overlap warnings**: get told when two worktrees change the same file, plus an activity timeline and browser notifications
- **Read-only and local**: runs no git command that writes, and listens on `127.0.0.1` only
- **Three UI languages**: English, Simplified Chinese and Traditional Chinese

## Quick start

Git must be installed. Pick one way to get the tool:

**Option 1: dotnet tool** (needs the .NET 11 SDK)

```powershell
dotnet tool install -g GitWorktreeMonitor
git-worktree-monitor
```

**Option 2: portable build** (no .NET needed). Download the archive for your platform (win/linux/osx, x64 and arm64) from [GitHub Releases](https://github.com/coldhighsun/GitWorktreeMonitor/releases), unpack it and run `git-worktree-monitor`.

**Option 3: from source** (needs the .NET 11 SDK)

```powershell
git clone https://github.com/coldhighsun/GitWorktreeMonitor.git
cd GitWorktreeMonitor
dotnet run --project src/GitWorktreeMonitor.Server
```

## Usage

1. Start the tool. <http://127.0.0.1:5199> opens in your browser automatically.
2. Enter the path of a repository (or of any of its worktrees) in **Add repository** on the left, then click **Add**.
3. Pick a worktree card to see its changes, switch to **Graph** for the position ruler, and enable browser notifications if you want alerts.

Command-line options:

| Option | Description |
|---|---|
| `--port <port>` | Port to listen on, 5199 by default |
| `--no-browser` | Do not open the browser on startup |
| `--data-dir <directory>` | Directory for configuration and timelines, `%LOCALAPPDATA%\GitWorktreeMonitor` by default |
| `-h`, `--help` | Show the usage and exit |
| `--version` | Show the version and exit |

With `dotnet run`, put options after `--`, for example `dotnet run --project src/GitWorktreeMonitor.Server -- --port 6000`.

## Tips

- Timeline column: drag its left edge to resize, double-click to reset; the **»** button collapses it to the right
- File list: drag the divider between it and the diff, double-click to reset
- The left sidebar collapses to a narrow strip and expands again

## Language

The page follows the browser language at first; switch with `简 | 繁 | EN` at the top of the sidebar, and the choice is remembered.
Console messages follow the system language. Errors reported by git or the operating system are shown as they are.
Timeline entries recorded by earlier versions stay in Chinese.

## Build a single exe

```powershell
dotnet publish src/GitWorktreeMonitor.Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

The result is `publish/git-worktree-monitor.exe` with the web assets embedded. The target machine still needs git.

Versions come from git tags via MinVer. Pushing a tag such as `v1.2.3` runs the CI workflow, which publishes the package to nuget.org (Trusted Publishing) and creates a GitHub release with the portable builds attached.

## Read-only towards repositories

The tool runs no git command that writes to a repository: it sets `GIT_OPTIONAL_LOCKS=0`, turns off fsmonitor and
automatic index refresh, and diffs run no external programs. It therefore never competes with a working AI for `index.lock`.

The server listens on `127.0.0.1` only and rejects other hosts and cross-origin write requests.

## Behavior and limitations

- Changes are detected by watching files, with polling as a fallback (every 5 seconds by default; adjustable under **Advanced settings**, 2 to 300 seconds)
- The timeline records only changes made while the tool is running, and keeps the latest 2000 entries per repository
- The timeline column can be narrowed to one worktree, to files, commits or branch and worktree changes, and to a text found in the path or worktree name (the choice of groups is remembered). Entries are grouped by day, and "Load earlier entries" fetches 300 more each time, up to the 2000 kept
- Two worktrees changing the same file are reported as overlapping. Where their changed lines can be compared (same fork point, text files, at most 50 overlapping files per repository), changes to different parts of the file are shown quietly with no notification, and only changes to the same or adjacent lines raise the "same lines" warning and notification. Otherwise the overlap is reported at file level, which does not mean they will conflict
- git does not record where a worktree was created from, so the graph is derived from the commit history of each branch, looking back at most 2000 commits
- A worktree is flagged as removable when its branch has been merged into the base branch (it has moved since it was created, has no commits of its own and no uncommitted changes, is not locked or recently active), or when its directory is gone. Squash and rebase merges are not detected. The tool only offers the commands to copy and never runs them
- Each worktree can have a base branch of its own (field under the repository settings), for worktrees branched off something other than the repository's base branch. Its ahead/behind numbers, "against the base branch" diff, overlap check and removal hint then use that branch; empty follows the repository again, and a branch that no longer exists falls back to the repository's with a red mark. The position ruler is still drawn against the repository's base branch and only labels such worktrees. Lines of two worktrees with different bases can rarely be compared, so their overlap stays "unknown"
- The remote gap (↑ ahead, ↓ behind an upstream) is read from the remote-tracking branches as they are; the tool never runs `git fetch`, so it is only as fresh as your last fetch. It shows for a worktree's own upstream, and for the base branch when that is a local branch (not when it is `origin/...`)
- Browser notifications require the page to stay open
- Each worktree lists at most 2000 changed files (tracked changes first); lines are not counted for untracked files over 1 MB; a single file diff is truncated beyond about 500,000 characters
- When more than 20 files change in the same way during one refresh, the timeline records one summary; more than 5 new overlaps at once raise a single notification
- A bare repository with several worktrees is supported; the bare repository needs at least one worktree
- File events inside `node_modules`, `bin` and `obj` are ignored by default (polling still finds changes there that git does not ignore). **Advanced settings** takes other directory names, one per line; only plain names are supported, not paths or patterns
- **Advanced settings** also sets how long a worktree counts as active (2 minutes by default). The checkbox in a repository's settings mutes its notifications in this browser
- On Windows, a parent directory of a worktree may not be renameable while it is monitored
- The tool cannot tell which AI or process made a change

## Code layout

Dependencies point one way: `Server → Core → Git → Contracts`.

| Project | Content |
|---|---|
| `GitWorktreeMonitor.Contracts` | Data types and `IMonitorService`, no dependencies |
| `GitWorktreeMonitor.Git` | Runs git and parses its output |
| `GitWorktreeMonitor.Core` | Watching, refreshing, timeline, alerts, position ruler, persistence |
| `GitWorktreeMonitor.Server` | HTTP/SSE API and web page |

User-facing text leaves the backend as a message code with arguments (`UiText`); the translations live in
`src/GitWorktreeMonitor.Server/wwwroot/i18n.js`.

A client UI added later can reference Core in process (`services.AddWorktreeMonitor()`, then use `IMonitorService`),
or reference Contracts and connect to the server over HTTP/SSE.

## Tests

```powershell
dotnet test
```

The pure logic of the web UI is tested with the built-in Node.js test runner (Node 20 or later, no packages to install):

```powershell
node --test
```
