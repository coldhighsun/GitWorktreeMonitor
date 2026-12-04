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

[English](README.md) | [简体中文](README.zh-CN.md) | 繁體中文

</div>

---

**在一個瀏覽器頁面裡，即時查看每個 AI 在每個 git worktree 裡做了什麼。**

當多個 AI（或你自己）在並行的 git worktree 裡開發時，很難知道誰改了什麼、誰落後了、誰快要衝突了。Git Worktree Monitor 監看你儲存庫的所有 worktree，用一個本機網頁呈現分支、diff、同步狀態和重疊變更。它只讀取，不會往你的儲存庫寫入任何東西。

<p align="center">
  <a href="docs/images/zh-TW/main.png"><img src="docs/images/zh-TW/main.png" alt="卡片檢視與即時 diff" width="49%" /></a>
  <a href="docs/images/zh-TW/graph.png"><img src="docs/images/zh-TW/graph.png" alt="位置標尺" width="49%" /></a>
</p>

## 功能亮點

- **自動發現**：新增一次儲存庫，所有 worktree 自動出現，新增和刪除即時反映
- **狀態一目了然**：分支、變更檔案、增刪行數、領先/落後提交數、最後活動時間
- **即時 diff**：分「未提交」和「相對基準分支」兩種範圍，檔案清單寬度可調
- **位置標尺圖**：基準分支為橫軸，每個 worktree 一列，標出分叉位置和「已同步 / 可快轉 / 需變基 / 落後」
- **重疊預警**：兩個 worktree 改了同一個檔案時提醒你，另有活動時間軸和瀏覽器通知
- **唯讀且本機**：不執行任何會寫入儲存庫的 git 命令，只監聽 `127.0.0.1`
- **三種介面語言**：簡體中文、繁體中文、英文

## 快速開始

需要先安裝 git。任選一種方式取得：

**方式一：dotnet tool**（需要 .NET 11 SDK）

```powershell
dotnet tool install -g GitWorktreeMonitor
git-worktree-monitor
```

**方式二：可攜式套件**（不需安裝 .NET）：從 [GitHub Releases](https://github.com/coldhighsun/GitWorktreeMonitor/releases) 下載對應平台（win/linux/osx，x64 與 arm64）的壓縮檔，解壓後執行 `git-worktree-monitor`。

**方式三：從原始碼執行**（需要 .NET 11 SDK）

```powershell
git clone https://github.com/coldhighsun/GitWorktreeMonitor.git
cd GitWorktreeMonitor
dotnet run --project src/GitWorktreeMonitor.Server
```

## 使用

1. 啟動後自動開啟 <http://127.0.0.1:5199>。
2. 在左側「新增儲存庫」輸入儲存庫（或其任一 worktree）的路徑，按「新增」。
3. 點選 worktree 卡片檢視變更，切到「關係圖」看位置標尺，需要提醒時開啟瀏覽器通知。

命令列參數：

| 參數 | 說明 |
|---|---|
| `--port <連接埠>` | 監聽連接埠，預設 5199 |
| `--no-browser` | 啟動時不開啟瀏覽器 |
| `--data-dir <目錄>` | 設定與時間軸目錄，預設 `%LOCALAPPDATA%\GitWorktreeMonitor` |
| `-h`, `--help` | 顯示說明並結束 |
| `--version` | 顯示版本號並結束 |

透過 `dotnet run` 傳參數時寫在 `--` 之後，例如 `dotnet run --project src/GitWorktreeMonitor.Server -- --port 6000`。

## 小技巧

- 時間軸欄：拖曳左邊緣調整寬度，按兩下恢復預設；按 **»** 可收合到右側
- 檔案清單：拖曳它與變更詳情之間的分隔線調整寬度，按兩下恢復預設
- 左側欄可收合為窄條，再點一下展開

## 介面語言

首次開啟時跟隨瀏覽器語言，可用側欄頂部的 `简 | 繁 | EN` 切換，選擇會被記住。
主控台提示跟隨系統語言。git 或作業系統自身的錯誤訊息原樣顯示。
舊版本記錄的時間軸項目維持簡體中文。

## 打包為單一 exe

```powershell
dotnet publish src/GitWorktreeMonitor.Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

產物是 `publish/git-worktree-monitor.exe`，網頁資源已內嵌。目標機器仍需安裝 git。

版本號由 MinVer 根據 git tag 產生。推送形如 `v1.2.3` 的 tag 會觸發 CI：透過 Trusted Publishing 發佈到 nuget.org，並建立附帶可攜式套件的 GitHub Release。

## 對儲存庫唯讀

工具不執行任何會寫入儲存庫的 git 指令：設定 `GIT_OPTIONAL_LOCKS=0`，關閉 fsmonitor 與索引自動重新整理，
diff 不執行外部程式。因此不會與正在工作的 AI 爭搶 `index.lock`。

服務只監聽 `127.0.0.1`，並拒絕其他 Host 與跨來源寫入請求。

## 行為說明與限制

- 變化靠檔案監聽發現，另有輪詢作為備援（預設每 5 秒一次，可在「進階設定」裡改為 2 到 300 秒）
- 時間軸只記錄工具執行期間的變化，每個儲存庫保留最近 2000 筆
- 時間軸可以只看某個 worktree、只看檔案 / 提交 / 分支與 worktree 變化，也可以依路徑或 worktree 名搜尋（類別的選擇會被記住）。記錄依天分組，「載入更早的記錄」每次多取 300 筆，最多到保留的 2000 筆
- 兩個 worktree 改了同一個檔案就算重疊。能逐行比較時（同一分岔點、文字檔，每個儲存庫最多分析 50 個重疊檔案），改的是檔案不同部分只在介面裡淡色顯示、不發通知；只有改了相同或相鄰的行，才會出現「相同的行」警告並發通知。無法比較時按檔案層級處理，不代表一定會衝突
- git 不記錄 worktree 是從哪裡建立的，關係圖依據各分支的提交歷史推算，最多回溯 2000 個提交
- 當 worktree 的分支已合入基準分支（建立後動過、沒有獨有提交、沒有未提交變更、未鎖定且近期不活躍），或其目錄已不存在時，會標為可清理。不偵測 squash 和 rebase 合併。本工具只提供可複製的指令，從不執行
- 每個 worktree 可以單獨設定基準分支（儲存庫設定下方的輸入框），用於不是從儲存庫基準分支拉出來的 worktree。它的領先/落後、「相對基準分支」的 diff、重疊判斷和清理建議都按這個分支計算；留空則重新跟隨儲存庫，分支不存在時回退到儲存庫的基準並標紅。關係圖仍按儲存庫的基準分支繪製，只給這類 worktree 加標註。基準不同的兩個 worktree 通常無法逐行比較，所以它們的重疊維持「未知」
- 與遠端的差距（相對 upstream 的 ↑ 領先、↓ 落後）直接讀取現有的遠端追蹤分支；本工具從不執行 `git fetch`，所以只和你上次 fetch 的結果一樣新。它顯示在各 worktree 自己的 upstream 上，以及基準分支為本地分支時的基準分支上（基準為 `origin/...` 時不顯示）
- 瀏覽器通知需要頁面保持開啟
- 每個 worktree 最多列出 2000 個變更檔案（優先保留已追蹤的變更）；超過 1 MB 的未追蹤檔案不統計行數；單檔 diff 超過約 50 萬字元會截斷
- 一次重新整理中同類檔案變化超過 20 個時，時間軸只記一筆彙總；一次出現超過 5 個新重疊時只發一則通知
- 支援「裸儲存庫 + 多個 worktree」的配置，裸儲存庫至少要有一個 worktree
- 預設忽略 `node_modules`、`bin`、`obj` 內的檔案事件（輪詢仍會發現其中未被 git 忽略的變更）。「進階設定」裡可以另加目錄名，每行一個；只支援單個目錄名，不支援路徑或萬用字元
- 「進階設定」還能設定 worktree 多久內算「活躍」（預設 2 分鐘）。儲存庫設定裡的核取方塊可在目前瀏覽器中靜音該儲存庫的通知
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

網頁介面的純邏輯用 Node.js 內建的測試執行器測試（Node 20 以上，不需安裝任何套件）：

```powershell
node --test
```
