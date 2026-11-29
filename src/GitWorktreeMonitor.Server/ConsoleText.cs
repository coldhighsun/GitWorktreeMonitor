using System.Globalization;

namespace GitWorktreeMonitor.Server;

/// <summary>Console messages in the language of the system: Traditional Chinese for zh-TW, zh-HK, zh-MO and zh-Hant, Simplified Chinese for any other Chinese culture, otherwise English.</summary>
/// <param name="culture">The user interface culture.</param>
public sealed class ConsoleText(CultureInfo culture)
{
    private readonly bool _chinese = culture.TwoLetterISOLanguageName == "zh";

    private readonly bool _traditional = culture.TwoLetterISOLanguageName == "zh"
        && (culture.Name.Contains("Hant", StringComparison.OrdinalIgnoreCase)
            || culture.Name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase)
            || culture.Name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase)
            || culture.Name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase));

    private string Pick(string simplified, string traditional, string english) =>
        _traditional ? traditional : _chinese ? simplified : english;

    /// <summary>The port argument is not a valid port.</summary>
    public string InvalidPort(string value) =>
        Pick($"无效的端口：{value}", $"無效的連接埠：{value}", $"Invalid port: {value}");

    /// <summary>The server could not listen.</summary>
    public string ListenFailed(int port, string detail) => Pick(
        $"无法监听 127.0.0.1:{port}：{detail}",
        $"無法監聽 127.0.0.1:{port}：{detail}",
        $"Cannot listen on 127.0.0.1:{port}: {detail}");

    /// <summary>What to do when listening failed.</summary>
    public string PortInUseHint => Pick(
        "端口可能已被占用，可用 --port 指定其他端口。",
        "連接埠可能已被占用，可用 --port 指定其他連接埠。",
        "The port may be in use; choose another one with --port.");

    /// <summary>The server is running.</summary>
    public string Started(string url) => Pick(
        $"Git Worktree Monitor 已启动：{url}（Ctrl+C 退出）",
        $"Git Worktree Monitor 已啟動：{url}（Ctrl+C 結束）",
        $"Git Worktree Monitor started: {url} (Ctrl+C to quit)");

    /// <summary>The browser could not be opened.</summary>
    public string BrowserFailed => Pick(
        "无法自动打开浏览器，请手动访问上面的地址。",
        "無法自動開啟瀏覽器，請手動前往上面的網址。",
        "Could not open the browser; visit the address above.");

    /// <summary>A newer release exists on GitHub.</summary>
    public string UpdateAvailable(string current, string latest, string url) => Pick(
        $"发现新版本 {latest}（当前 {current}）：{url}\n更新命令：dotnet tool update -g GitWorktreeMonitor",
        $"發現新版本 {latest}（目前 {current}）：{url}\n更新指令：dotnet tool update -g GitWorktreeMonitor",
        $"A new version {latest} is available (current {current}): {url}\nUpdate with: dotnet tool update -g GitWorktreeMonitor");

    /// <summary>Description of --no-update-check in --help.</summary>
    public string NoUpdateCheckDescription => Pick(
        "启动时不从 GitHub 检查更新（也可设置环境变量 GWM_NO_UPDATE_CHECK=1）。",
        "啟動時不從 GitHub 檢查更新（也可設定環境變數 GWM_NO_UPDATE_CHECK=1）。",
        "Do not check GitHub for a newer version on start (or set GWM_NO_UPDATE_CHECK=1).");

    /// <summary>Description of the root command in --help.</summary>
    public string AppDescription => Pick(
        "Git Worktree Monitor：在本地网页上同时查看多个 git worktree 的状态（对仓库只读）。",
        "Git Worktree Monitor：在本機網頁上同時查看多個 git worktree 的狀態（對儲存庫唯讀）。",
        "Git Worktree Monitor: a local web dashboard for the state of several git worktrees (read-only towards your repositories).");

    /// <summary>Description of --port in --help.</summary>
    public string PortDescription(int defaultPort) => Pick(
        $"监听的本地端口（默认 {defaultPort}）。",
        $"監聽的本機連接埠（預設 {defaultPort}）。",
        $"Local port to listen on (default {defaultPort}).");

    /// <summary>Description of --data-dir in --help.</summary>
    public string DataDirDescription => Pick("保存数据的目录。", "儲存資料的目錄。", "Directory where data is stored.");

    /// <summary>Description of --no-browser in --help.</summary>
    public string NoBrowserDescription => Pick(
        "启动后不自动打开浏览器。", "啟動後不自動開啟瀏覽器。", "Do not open the browser on start.");
}
