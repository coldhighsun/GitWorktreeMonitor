namespace GitWorktreeMonitor.Server.Tests;

public class AppVersionTests
{
    [Theory]
    [InlineData("1.2.3+abcdef", "1.2.3")]
    [InlineData("0.0.0-preview.0.5", "0.0.0-preview.0.5")]
    [InlineData(null, "unknown")]
    [InlineData("", "unknown")]
    public void Normalize_DropsBuildMetadata(string? raw, string expected) =>
        Assert.Equal(expected, AppVersion.Normalize(raw));
}
