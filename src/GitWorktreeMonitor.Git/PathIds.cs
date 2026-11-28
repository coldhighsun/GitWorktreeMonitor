using System.Security.Cryptography;
using System.Text;

namespace GitWorktreeMonitor.Git;

/// <summary>路径归一化与由路径派生的稳定标识。</summary>
public static class PathIds
{
    /// <summary>转为绝对路径并去掉末尾分隔符。</summary>
    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>路径的短标识；Windows 上忽略大小写。</summary>
    public static string For(string path)
    {
        var normalized = Normalize(path);
        if (OperatingSystem.IsWindows())
            normalized = normalized.ToLowerInvariant();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..12];
    }
}
