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
}
