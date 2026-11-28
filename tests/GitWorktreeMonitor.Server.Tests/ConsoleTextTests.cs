using System.Globalization;

namespace GitWorktreeMonitor.Server.Tests;

public class ConsoleTextTests
{
    [Theory]
    [InlineData("zh-CN", "已启动")]
    [InlineData("zh-TW", "已启动")]
    [InlineData("en-US", "started")]
    [InlineData("de-DE", "started")]
    public void Started_FollowsCulture(string culture, string expected)
    {
        var text = new ConsoleText(CultureInfo.GetCultureInfo(culture)).Started("http://x");

        Assert.Contains(expected, text);
        Assert.Contains("http://x", text);
    }
}
