using System.Globalization;

namespace GitWorktreeMonitor.Server;

/// <summary>Console messages in the language of the system: Chinese for any Chinese culture, otherwise English.</summary>
/// <param name="culture">The user interface culture.</param>
public sealed class ConsoleText(CultureInfo culture)
{
    private readonly bool _chinese = culture.TwoLetterISOLanguageName == "zh";

    /// <summary>The port argument is not a valid port.</summary>
    public string InvalidPort(string value) => _chinese ? $"无效的端口：{value}" : $"Invalid port: {value}";

    /// <summary>The server could not listen.</summary>
    public string ListenFailed(int port, string detail) =>
        _chinese ? $"无法监听 127.0.0.1:{port}：{detail}" : $"Cannot listen on 127.0.0.1:{port}: {detail}";

    /// <summary>What to do when listening failed.</summary>
    public string PortInUseHint => _chinese
        ? "端口可能已被占用，可用 --port 指定其他端口。"
        : "The port may be in use; choose another one with --port.";

    /// <summary>The server is running.</summary>
    public string Started(string url) => _chinese
        ? $"Git Worktree Monitor 已启动：{url}（Ctrl+C 退出）"
        : $"Git Worktree Monitor started: {url} (Ctrl+C to quit)";

    /// <summary>The browser could not be opened.</summary>
    public string BrowserFailed => _chinese
        ? "无法自动打开浏览器，请手动访问上面的地址。"
        : "Could not open the browser; visit the address above.";

    /// <summary>A newer release exists on GitHub.</summary>
    public string UpdateAvailable(string current, string latest, string url) => _chinese
        ? $"发现新版本 {latest}（当前 {current}）：{url}\n更新命令：dotnet tool update -g GitWorktreeMonitor"
        : $"A new version {latest} is available (current {current}): {url}\nUpdate with: dotnet tool update -g GitWorktreeMonitor";

    /// <summary>Description of --no-update-check in --help.</summary>
    public string NoUpdateCheckDescription => _chinese
        ? "启动时不从 GitHub 检查更新（也可设置环境变量 GWM_NO_UPDATE_CHECK=1）。"
        : "Do not check GitHub for a newer version on start (or set GWM_NO_UPDATE_CHECK=1).";

    /// <summary>Description of the root command in --help.</summary>
    public string AppDescription => _chinese
        ? "Git Worktree Monitor：在本地网页上同时查看多个 git worktree 的状态（对仓库只读）。"
        : "Git Worktree Monitor: a local web dashboard for the state of several git worktrees (read-only towards your repositories).";

    /// <summary>Description of --port in --help.</summary>
    public string PortDescription(int defaultPort) =>
        _chinese ? $"监听的本地端口（默认 {defaultPort}）。" : $"Local port to listen on (default {defaultPort}).";

    /// <summary>Description of --data-dir in --help.</summary>
    public string DataDirDescription => _chinese ? "保存数据的目录。" : "Directory where data is stored.";

    /// <summary>Description of --no-browser in --help.</summary>
    public string NoBrowserDescription => _chinese ? "启动后不自动打开浏览器。" : "Do not open the browser on start.";
}
