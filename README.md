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

English | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md)

</div>

---

When AI agents work in several git worktrees at once, watch what is happening in each of them on a local web page.

<p align="center">
  <a href="docs/images/en/main.png"><img src="docs/images/en/main.png" alt="Cards view with a live diff" width="49%" /></a>
  <a href="docs/images/en/graph.png"><img src="docs/images/en/graph.png" alt="Position ruler" width="49%" /></a>
</p>

- Multiple repositories; every worktree is discovered automatically, and additions and removals show up live
- Branch, changed files, added and removed lines, commits ahead and behind, time of last activity
- Live diffs, either "uncommitted" or "against the base branch"
- Activity timeline, warnings for changes overlapping across worktrees, browser notifications
- Position ruler: the base branch is the axis and each worktree a row showing where it forked and whether it is in sync, can fast-forward, needs a rebase or is behind; open a row to see its commits
- Resizable timeline column: drag its left edge, double-click to reset
- Resizable file list: drag the divider between it and the diff, double-click to reset
- The left sidebar collapses to a narrow strip and expands again

## Run

Requires the .NET 11 SDK and git.

```powershell
dotnet run --project src/GitWorktreeMonitor.Server
```

<http://127.0.0.1:5199> opens automatically. Add a repository by entering its path (or the path of any of its worktrees) on the left.

| Option | Description |
|---|---|
| `--port <port>` | Port to listen on, 5199 by default |
| `--no-browser` | Do not open the browser on startup |
| `--data-dir <directory>` | Directory for configuration and timelines, `%LOCALAPPDATA%\GitWorktreeMonitor` by default |
| `-h`, `--help` | Show the usage and exit |
| `--version` | Show the version and exit |

With `dotnet run`, put options after `--`, for example `dotnet run --project src/GitWorktreeMonitor.Server -- --port 6000`.

## Language

The page is available in English, Simplified Chinese and Traditional Chinese. It follows the browser language at first; switch with `简 | 繁 | EN` at the top of the sidebar, and the choice is remembered.
Console messages follow the system language. Errors reported by git or the operating system are shown as they are.
Timeline entries recorded by earlier versions stay in Chinese.

## Install as a dotnet tool

```powershell
dotnet tool install -g GitWorktreeMonitor
git-worktree-monitor
```

Versions come from git tags via MinVer. Pushing a tag such as `v1.2.3` runs the CI workflow, which publishes the package to nuget.org (Trusted Publishing) and creates a GitHub release.

Portable builds that bundle the .NET runtime (win/linux/osx, x64 and arm64) are attached to each [GitHub release](https://github.com/coldhighsun/GitWorktreeMonitor/releases); unpack and run, git is still required.

## Publish as a single exe

```powershell
dotnet publish src/GitWorktreeMonitor.Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

The result is `publish/git-worktree-monitor.exe` with the web assets embedded. The target machine still needs git.

## Read-only towards repositories

The tool runs no git command that writes to a repository: it sets `GIT_OPTIONAL_LOCKS=0`, turns off fsmonitor and
automatic index refresh, and diffs run no external programs. It therefore never competes with a working AI for `index.lock`.

The server listens on `127.0.0.1` only and rejects other hosts and cross-origin write requests.

## Behavior and limitations

- Changes are detected by watching files, with polling every 5 seconds as a fallback
- The timeline records only changes made while the tool is running, and keeps the latest 2000 entries per repository
- Overlap warnings are per file: two worktrees changing the same path are reported, which does not mean they will conflict
- git does not record where a worktree was created from, so the graph is derived from the commit history of each branch, looking back at most 2000 commits
- Browser notifications require the page to stay open
- Each worktree lists at most 2000 changed files (tracked changes first); lines are not counted for untracked files over 1 MB; a single file diff is truncated beyond about 500,000 characters
- When more than 20 files change in the same way during one refresh, the timeline records one summary; more than 5 new overlaps at once raise a single notification
- A bare repository with several worktrees is supported; the bare repository needs at least one worktree
- File events inside `node_modules`, `bin` and `obj` are ignored (polling still finds changes there that git does not ignore)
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
