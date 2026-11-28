namespace GitWorktreeMonitor.Core;

/// <summary>监控的运行参数。</summary>
public sealed class MonitorOptions
{
    /// <summary>配置与时间线的存放目录。</summary>
    public string DataDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitWorktreeMonitor");

    /// <summary>兜底轮询间隔。</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>文件事件的静默防抖时间。</summary>
    public TimeSpan Quiet { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>持续写入时最长多久必须刷新一次。</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>距最后一次变化多久内算活跃。</summary>
    public TimeSpan ActiveWindow { get; set; } = TimeSpan.FromMinutes(2);
}
