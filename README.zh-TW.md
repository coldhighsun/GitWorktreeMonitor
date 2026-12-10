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

[English](README.md) | [简体中文](README.zh-CN.md) | 繁體中文
</div>

---

**在一個桌面視窗裡，即時查看每個 AI 在每個 git worktree 裡做了什麼。**

當多個 AI（或你自己）在並行的 git worktree 裡開發時，很難知道誰改了什麼、誰落後了、誰快要衝突了。Git Worktree Monitor 是一款原生桌面應用程式（Avalonia），支援 Windows、Linux、macOS，監視你儲存庫的所有 worktree，顯示分支、diff、同步狀態和重疊變更。它只讀取，不會往你的儲存庫寫入任何東西。

<p align="center">
  <a href="docs/images/zh-TW/main.png"><img src="docs/images/zh-TW/main.png" alt="worktree 清單與即時 diff" width="49%" /></a>
  <a href="docs/images/zh-TW/graph.png"><img src="docs/images/zh-TW/graph.png" alt="關係圖" width="49%" /></a>
</p>

## 亮點

- **自動發現**：新增一次儲存庫，所有 worktree 自動找到，新增和刪除即時顯示
- **狀態一目了然**：分支、變更檔案、增刪行數、領先和落後的提交數、最近活動時間
- **即時 diff**：「未提交」或「相對基準分支」，統一或並排顯示，檔案清單可篩選（樹狀或平鋪）
- **關係圖**：以基準分支為軸，每個 worktree 一條泳道，顯示它從哪裡分出、是否同步、能否快轉、需要變基還是已落後
- **重疊預警**：提示列列出被多個 worktree 同時修改的檔案（同一行、同一檔案、未逐行比較），點擊即可跳轉；另有活動時間軸和通知
- **唯讀**：不執行任何會寫入儲存庫的 git 命令
- **三種介面語言、兩種主題**：簡體中文、繁體中文、English；淺色、深色或跟隨系統

## 安裝與執行

需要已安裝 git。

**下載**（不需要 .NET），從 [GitHub Releases](https://github.com/coldhighsun/GitWorktreeMonitor/releases) 取得：

- macOS：`git-worktree-monitor-desktop-*-osx-arm64.dmg`（Apple 晶片）或 `-osx-x64.dmg`（Intel）。開啟後把應用程式拖到「應用程式」。應用程式只做了臨時簽章、未經公證，首次開啟請按右鍵 → 打開，或執行 `xattr -dr com.apple.quarantine "/Applications/Git Worktree Monitor.app"`
- Windows 與 Linux：下載 win/linux 對應的 `git-worktree-monitor-desktop-*`（x64 和 arm64），解壓縮後執行

**從原始碼執行**（需要 .NET 11 SDK）：

```powershell
git clone https://github.com/coldhighsun/GitWorktreeMonitor.git
cd GitWorktreeMonitor
dotnet run --project src/GitWorktreeMonitor.Desktop
```

選項（`dotnet run` 時放在 `--` 之後）：`--data-dir <目錄>` 指定設定與時間軸目錄（預設 `%LOCALAPPDATA%\GitWorktreeMonitor`），`--no-update-check`。

## 使用

1. 點「新增儲存庫」（或把資料夾拖曳到視窗上），填入儲存庫或其任一 worktree 的路徑。
2. 在清單中選一個 worktree 查看變更檔案和 diff；**關係圖**顯示沿基準分支的泳道，**活動**顯示時間軸。
3. worktree 的 `⋯` 選單可複製路徑、在檔案管理員或終端機中開啟；頂部的分支標籤用來設定基準分支。
4. **設定**裡有語言、主題、監控選項和通知。

## 桌面端特性

- 語言和主題在設定中切換（首次跟隨系統語言），兩項選擇都記在資料目錄的 `ui.json` 中
- Windows 與 macOS：系統匣圖示在同一行被多處修改時顯示紅點，關閉視窗時程式留在系統匣（可在設定中關閉；Linux 沒有系統匣，因為許多桌面環境缺少系統匣宿主）。同一個資料目錄只能被一個執行個體使用
- 通知：視窗在背景時使用系統通知（macOS `osascript`、Linux `notify-send`、Windows toast），否則在視窗內提示
- Linux 需要安裝 `libnotify`（`notify-send`）以使用系統通知，並安裝含中文的字型

## 打包成單一檔案

```powershell
dotnet publish src/GitWorktreeMonitor.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

目標機器仍需要 git。在 macOS 上，`build/macos/package.sh osx-arm64 1.2.3` 會產生應用程式套件和 `.dmg`（需在 Mac 上執行）。版本號由 MinVer 從 git 標籤產生。推送 `v1.2.3` 這樣的標籤會觸發 CI，建立附帶可攜版的 GitHub Release。

## 對儲存庫唯讀

本工具不執行任何會寫入儲存庫的 git 命令：設定 `GIT_OPTIONAL_LOCKS=0`，關閉 fsmonitor 和自動重新整理索引，diff 不呼叫外部程式。因此不會和正在工作的 AI 爭搶 `index.lock`。

## 行為與限制

- 透過監視檔案偵測變化，輪詢作為備援（預設每 60 秒，可在**設定 → 監控**中調整，2 到 300 秒）
- 時間軸只記錄應用程式執行期間發生的變化，每個儲存庫保留最近 2000 筆
- 活動檢視可以只看某個 worktree、檔案、提交或分支與 worktree 變化，也可依路徑或 worktree 名稱中的文字篩選（選擇的分組會被記住）。項目按天分組，「載入更早的記錄」每次多取 300 筆，最多保留的 2000 筆
- 兩個 worktree 改了同一個檔案就算重疊。能逐行比較時（同一分岔點、文字檔案、每個儲存庫最多 50 個重疊檔案），改動在檔案不同位置的只安靜地顯示、不發通知，只有改到相同或相鄰的行才出現「同一行」警告和通知；否則按檔案層級回報，這不代表一定會衝突
- git 不記錄 worktree 是從哪裡建立的，所以關係圖根據每個分支的提交歷史推算，最多回看 2000 個提交
- worktree 在其分支已合併進基準分支（建立後分支前進過、沒有自己的提交、沒有未提交變更、未鎖定且近期不活躍），或目錄已不存在時，會被標記為可清理。不識別 squash 和 rebase 合併。應用程式只提供可複製的命令，從不替你執行
- 每個 worktree 可以有自己的基準分支（詳情標頭的分支圖示），適用於不是從儲存庫基準分支切出的 worktree。它的領先落後數、「相對基準分支」diff、重疊檢查和清理提示都會用這個分支；留空則跟隨儲存庫，分支不存在時回退到儲存庫的並標紅。關係圖仍以儲存庫的基準分支繪製，只給這類 worktree 加標註。基準不同的兩個 worktree 很少能逐行比較，所以它們的重疊保持「未逐行比較」
- 與遠端的差距（↑ 領先、↓ 落後於上游）按遠端追蹤分支現狀讀取；應用程式從不執行 `git fetch`，所以新舊取決於你上次 fetch。它顯示在 worktree 自己的上游上，基準分支是本地分支時也顯示（`origin/...` 則不顯示）
- 每個 worktree 最多列出 2000 個變更檔案（先列已追蹤的變更）；超過 1 MB 的未追蹤檔案不統計行數；單一檔案的 diff 超過約 500,000 個字元會被截斷
- 一次重新整理中超過 20 個檔案以相同方式變化時，時間軸只記一筆彙總；一次新增超過 5 個重疊只發一則通知
- 支援帶多個 worktree 的裸儲存庫，裸儲存庫至少要有一個 worktree
- 預設忽略 `node_modules`、`bin`、`obj` 內的檔案事件（輪詢仍能發現 git 不忽略的變更）。**設定 → 監控**可加入其他目錄名稱，每行一個，只支援純名稱，不支援路徑或模式
- **設定 → 監控**還可設定 worktree 保持「活躍」的時長（預設 2 分鐘）。儲存庫基準分支浮層裡的核取方塊可靜音該儲存庫的通知
- 在 Windows 上，被監視的 worktree 的上層目錄可能無法重新命名
- 應用程式無法判斷是哪個 AI 或程序做了變更

## 程式碼結構

相依方向單一：`Desktop → Core → Git → Contracts`。

| 專案 | 內容 |
|---|---|
| `GitWorktreeMonitor.Contracts` | 資料型別與 `IMonitorService`，無相依 |
| `GitWorktreeMonitor.Git` | 執行 git 並解析輸出 |
| `GitWorktreeMonitor.Core` | 監視、重新整理、時間軸、提醒、位置標尺、持久化 |
| `GitWorktreeMonitor.Desktop` | Avalonia 桌面應用程式，處理序內使用 Core |

面向使用者的文字以訊息代碼加參數（`UiText`）的形式從後端發出；譯文在 `src/GitWorktreeMonitor.Desktop/Resources/i18n/*.json`。

## 測試

```powershell
dotnet test
```
