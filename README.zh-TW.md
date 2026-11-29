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

用 AI 同時在多個 git worktree 裡開發時，用一個本機網頁即時查看每個 worktree 正在發生什麼。

<p align="center">
  <a href="docs/images/zh-TW/main.png"><img src="docs/images/zh-TW/main.png" alt="卡片檢視與即時 diff" width="49%" /></a>
  <a href="docs/images/zh-TW/graph.png"><img src="docs/images/zh-TW/graph.png" alt="位置標尺" width="49%" /></a>
</p>

- 多儲存庫；自動發現每個儲存庫的全部 worktree，新增和刪除即時反映
- 分支、變更檔案、增刪行數、領先/落後提交數、最後活動時間
- 即時 diff，分「未提交」和「相對基準分支」兩種範圍
- 活動時間軸、跨 worktree 的重疊變更預警、瀏覽器通知
- 位置標尺圖：基準分支為橫軸，每個 worktree 一列，標出分叉位置和「已同步 / 可快轉 / 需變基 / 落後」，點開看提交
- 時間軸欄寬度可調：拖曳左邊緣，按兩下恢復預設
- 檔案清單寬度可調：拖曳它與變更詳情之間的分隔線，按兩下恢復預設
- 左側欄可收合為窄條，再點一下展開

## 執行

需要 .NET 11 SDK 和 git。

```powershell
dotnet run --project src/GitWorktreeMonitor.Server
```

啟動後自動開啟 <http://127.0.0.1:5199>，在左側輸入儲存庫（或任一 worktree）的路徑新增。

| 參數 | 說明 |
|---|---|
| `--port <連接埠>` | 監聽連接埠，預設 5199 |
| `--no-browser` | 啟動時不開啟瀏覽器 |
| `--data-dir <目錄>` | 設定與時間軸目錄，預設 `%LOCALAPPDATA%\GitWorktreeMonitor` |
| `-h`, `--help` | 顯示說明並結束 |
| `--version` | 顯示版本號並結束 |

透過 `dotnet run` 傳參數時寫在 `--` 之後，例如 `dotnet run --project src/GitWorktreeMonitor.Server -- --port 6000`。

## 介面語言

網頁支援簡體中文、繁體中文和英文。首次開啟時跟隨瀏覽器語言，可用側欄頂部的 `简 | 繁 | EN` 切換，選擇會被記住。
主控台提示跟隨系統語言。git 或作業系統自身的錯誤訊息原樣顯示。
舊版本記錄的時間軸項目維持簡體中文。

## 作為 dotnet tool 安裝

```powershell
dotnet tool install -g GitWorktreeMonitor
git-worktree-monitor
```

版本號由 MinVer 根據 git tag 產生。推送形如 `v1.2.3` 的 tag 會觸發 CI：透過 Trusted Publishing 發佈到 nuget.org，並建立 GitHub Release。

每個 [GitHub Release](https://github.com/coldhighsun/GitWorktreeMonitor/releases) 都附帶內建 .NET 執行階段的可攜式套件（win/linux/osx，x64 與 arm64），解壓即用，仍需安裝 git。

## 發佈為單一 exe

```powershell
dotnet publish src/GitWorktreeMonitor.Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

產物是 `publish/git-worktree-monitor.exe`，網頁資源已內嵌。目標機器仍需安裝 git。

## 對儲存庫唯讀

工具不執行任何會寫入儲存庫的 git 指令：設定 `GIT_OPTIONAL_LOCKS=0`，關閉 fsmonitor 與索引自動重新整理，
diff 不執行外部程式。因此不會與正在工作的 AI 爭搶 `index.lock`。

服務只監聽 `127.0.0.1`，並拒絕其他 Host 與跨來源寫入請求。

## 行為說明與限制

- 變化靠檔案監聽發現，另有每 5 秒一次的輪詢作為備援
- 時間軸只記錄工具執行期間的變化，每個儲存庫保留最近 2000 筆
- 重疊預警是檔案層級的：兩個 worktree 改了同一路徑就提示，不代表一定會衝突
- git 不記錄 worktree 是從哪裡建立的，關係圖依據各分支的提交歷史推算，最多回溯 2000 個提交
- 瀏覽器通知需要頁面保持開啟
- 每個 worktree 最多列出 2000 個變更檔案（優先保留已追蹤的變更）；超過 1 MB 的未追蹤檔案不統計行數；單檔 diff 超過約 50 萬字元會截斷
- 一次重新整理中同類檔案變化超過 20 個時，時間軸只記一筆彙總；一次出現超過 5 個新重疊時只發一則通知
- 支援「裸儲存庫 + 多個 worktree」的配置，裸儲存庫至少要有一個 worktree
- `node_modules`、`bin`、`obj` 內的檔案事件會被忽略（輪詢仍會發現其中未被 git 忽略的變更）
- Windows 上監控期間可能無法重新命名包含某個 worktree 的上層目錄
- 工具無法辨識是哪個 AI 或程序做的變更

## 程式碼結構

相依方向單向：`Server → Core → Git → Contracts`。

| 專案 | 內容 |
|---|---|
| `GitWorktreeMonitor.Contracts` | 資料型別與 `IMonitorService`，無相依 |
| `GitWorktreeMonitor.Git` | 呼叫 git 並解析輸出 |
| `GitWorktreeMonitor.Core` | 監聽、重新整理、時間軸、預警、位置標尺、持久化 |
| `GitWorktreeMonitor.Server` | HTTP/SSE 介面與網頁 |

介面文字在後端以「訊息代碼 + 參數」（`UiText`）送出，譯文集中在
`src/GitWorktreeMonitor.Server/wwwroot/i18n.js`。

將來製作用戶端介面時，可以在行程內參考 Core（`services.AddWorktreeMonitor()` 後使用 `IMonitorService`），
或參考 Contracts 透過 HTTP/SSE 連接服務。

## 測試

```powershell
dotnet test
```
