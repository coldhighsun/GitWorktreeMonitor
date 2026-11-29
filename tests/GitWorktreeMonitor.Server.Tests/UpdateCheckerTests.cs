using System.Net;
using Microsoft.Extensions.Logging.Abstractions;

namespace GitWorktreeMonitor.Server.Tests;

public sealed class UpdateCheckerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("1.2.3", "v1.2.4", true)]
    [InlineData("1.2.3", "v1.2.3", false)]
    [InlineData("1.2.4", "v1.2.3", false)]
    [InlineData("1.2.3+abcdef", "v1.2.3", false)]
    [InlineData("1.2.3-preview.0.5+abc", "v1.2.3", true)]
    [InlineData("1.2.3-preview.0.5", "v1.2.2", false)]
    [InlineData("1.2.3", "v1.3.0", true)]
    [InlineData("unknown", "v9.0.0", false)]
    [InlineData("1.0.0", "not-a-version", false)]
    [InlineData("1.0.0", null, false)]
    public void IsNewer_ComparesVersions(string current, string? latest, bool expected) =>
        Assert.Equal(expected, UpdateChecker.IsNewer(current, latest));

    [Fact]
    public async Task CheckAsync_NewerRelease_IsReported()
    {
        var checker = Create(HttpStatusCode.OK, """{"tag_name":"v2.0.0","html_url":"https://github.com/o/r/releases/tag/v2.0.0"}""");

        var update = await checker.CheckAsync("1.0.0", Ct);

        Assert.Equal(new UpdateInfo("2.0.0", "https://github.com/o/r/releases/tag/v2.0.0"), update);
        Assert.Equal(update, checker.Available);
    }

    [Fact]
    public async Task CheckAsync_SameVersion_ReportsNothing()
    {
        var checker = Create(HttpStatusCode.OK, """{"tag_name":"v1.0.0","html_url":"https://github.com/o/r/releases/tag/v1.0.0"}""");

        Assert.Null(await checker.CheckAsync("1.0.0", Ct));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, """{"tag_name":"v2.0.0"}""")]
    [InlineData(HttpStatusCode.OK, """{"tag_name":"v2.0.0","html_url":"javascript:alert(1)"}""")]
    public async Task CheckAsync_BadResponse_ReportsNothingAndDoesNotThrow(HttpStatusCode status, string body)
    {
        var checker = Create(status, body);

        Assert.Null(await checker.CheckAsync("1.0.0", Ct));
    }

    private static UpdateChecker Create(HttpStatusCode status, string body) =>
        new(new HttpClient(new StubHandler(status, body)), NullLogger<UpdateChecker>.Instance);

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}
