using System.Globalization;

namespace GitWorktreeMonitor.Server.Tests;

public class ConsoleTextTests
{
    [Theory]
    [InlineData("zh-CN", "已启动")]
    [InlineData("zh-TW", "已啟動")]
    [InlineData("zh-HK", "已啟動")]
    [InlineData("zh-Hant", "已啟動")]
    [InlineData("en-US", "started")]
    [InlineData("de-DE", "started")]
    public void Started_FollowsCulture(string culture, string expected)
    {
        var text = new ConsoleText(CultureInfo.GetCultureInfo(culture)).Started("http://x");

        Assert.Contains(expected, text);
        Assert.Contains("http://x", text);
    }

    [Theory]
    [InlineData("zh-CN", "监听")]
    [InlineData("en-US", "listen")]
    public void PortDescription_FollowsCulture(string culture, string expected)
    {
        var text = new ConsoleText(CultureInfo.GetCultureInfo(culture)).PortDescription(5199);

        Assert.Contains(expected, text);
        Assert.Contains("5199", text);
    }
}
