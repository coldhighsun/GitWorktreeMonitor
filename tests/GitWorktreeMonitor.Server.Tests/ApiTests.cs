using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GitWorktreeMonitor.Core;
using GitWorktreeMonitor.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GitWorktreeMonitor.Server.Tests;

public sealed class ApiTests : IAsyncLifetime
{
    private readonly string _data = Path.Combine(Path.GetTempPath(), "gwm-tests", Guid.NewGuid().ToString("N"));
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;
    private TestRepo _repo = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _repo = await TestRepo.CreateAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("no-browser", "true");
            builder.UseSetting("no-update-check", "true");
            builder.ConfigureTestServices(services => services.AddSingleton(new MonitorOptions { DataDirectory = _data }));
        });
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        _repo.Dispose();
        if (Directory.Exists(_data))
            Directory.Delete(_data, true);
    }

    [Fact]
    public async Task Version_ReturnsCurrentVersion()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/version", Ct);

        Assert.Equal(AppVersion.Current, json.GetProperty("version").GetString());
    }

    [Fact]
    public async Task About_ReturnsProjectInformation()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/about", Ct);

        Assert.Equal(AppVersion.Current, json.GetProperty("version").GetString());
        Assert.Equal(AppVersion.Author, json.GetProperty("author").GetString());
        Assert.Equal(AppVersion.RepositoryUrl, json.GetProperty("repositoryUrl").GetString());
        Assert.Equal(AppVersion.License, json.GetProperty("license").GetString());
    }

    [Fact]
    public async Task Update_BeforeAnyCheck_IsNotAvailable()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/update", Ct);

        Assert.False(json.GetProperty("available").GetBoolean());
    }

    private async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private async Task<JsonElement> AddAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/repos", new { path = _repo.Root }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await JsonAsync(response);
    }

    [Fact]
    public async Task AddListRemove()
    {
        var added = await AddAsync();
        var id = added.GetProperty("id").GetString();
        Assert.Equal("repo", added.GetProperty("name").GetString());

        var list = await _client.GetFromJsonAsync<JsonElement>("/api/repos", Ct);
        Assert.Equal(1, list.GetArrayLength());

        var timeline = await _client.GetFromJsonAsync<JsonElement>($"/api/repos/{id}/timeline?limit=-5", Ct);
        Assert.Equal(0, timeline.GetArrayLength());

        var patched = await _client.PatchAsJsonAsync($"/api/repos/{id}", new { baseBranch = (string?)null }, Ct);
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        var unknown = await _client.PatchAsJsonAsync("/api/repos/unknown", new { baseBranch = "main" }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/repos/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/repos/{id}", Ct)).StatusCode);
    }

    [Theory]
    [InlineData("C:/definitely/not/here", "repo.directoryMissing")]
    [InlineData("", "repo.pathRequired")]
    [InlineData(null, "repo.pathRequired")]
    public async Task Add_Invalid_Returns400WithError(string? path, string code)
    {
        var response = await _client.PostAsJsonAsync("/api/repos", new { path }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await JsonAsync(response)).GetProperty("error").GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("127.0.0.1.evil.example")]
    public async Task ForeignHost_Returns403(string host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/repos");
        request.Headers.Host = host;

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(request, Ct)).StatusCode);
    }

    [Theory]
    [InlineData("http://evil.example", HttpStatusCode.Forbidden)]
    [InlineData("null", HttpStatusCode.Forbidden)]
    [InlineData("http://localhost:9999", HttpStatusCode.Forbidden)]
    [InlineData("http://localhost", HttpStatusCode.Created)]
    public async Task CrossOriginPost_Returns403(string origin, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/repos") { Content = JsonContent.Create(new { path = _repo.Root }) };
        request.Headers.Add("Origin", origin);

        Assert.Equal(expected, (await _client.SendAsync(request, Ct)).StatusCode);
    }

    [Fact]
    public async Task Diff_ReturnsHunksForChangedFileOnly()
    {
        _repo.Write("a b&c.txt", "x\n");
        var id = (await AddAsync()).GetProperty("worktrees")[0].GetProperty("id").GetString();
        var url = $"/api/worktrees/{id}/diff?scope=uncommitted&path=";

        var diff = await _client.GetFromJsonAsync<JsonElement>(url + Uri.EscapeDataString("a b&c.txt"), Ct);
        Assert.Equal("added", diff.GetProperty("hunks")[0].GetProperty("lines")[0].GetProperty("kind").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(url + "readme.txt", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(url + "..%2Fsecret", Ct)).StatusCode);
        var badScope = await _client.GetAsync($"/api/worktrees/{id}/diff?scope=9&path=readme.txt", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, badScope.StatusCode);
    }

    [Fact]
    public async Task Settings_OutOfRange_Returns400()
    {
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.PutAsJsonAsync("/api/settings", new { idleMinutes = 0 }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await _client.PutAsJsonAsync("/api/settings", new { idleMinutes = 8 }, Ct)).StatusCode);

        var settings = await _client.GetFromJsonAsync<JsonElement>("/api/settings", Ct);
        Assert.Equal(8, settings.GetProperty("idleMinutes").GetInt32());
    }

    [Fact]
    public async Task Settings_NewFieldsRoundTripAndDefaultsApply()
    {
        var first = await _client.GetFromJsonAsync<JsonElement>("/api/settings", Ct);
        Assert.Equal(JsonValueKind.Null, first.GetProperty("pollSeconds").ValueKind);
        Assert.Equal(["node_modules", "bin", "obj"], first.GetProperty("ignoredDirectories").EnumerateArray().Select(e => e.GetString()));

        var put = await _client.PutAsJsonAsync(
            "/api/settings", new { idleMinutes = 7, pollSeconds = 30, activeMinutes = 10, ignoredDirectories = new[] { " dist ", "", ".venv" } }, Ct);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var saved = await _client.GetFromJsonAsync<JsonElement>("/api/settings", Ct);
        Assert.Equal(30, saved.GetProperty("pollSeconds").GetInt32());
        Assert.Equal(10, saved.GetProperty("activeMinutes").GetInt32());
        Assert.Equal(["dist", ".venv"], saved.GetProperty("ignoredDirectories").EnumerateArray().Select(e => e.GetString()));

        // The whole set is replaced, so a body without the new fields puts them back to their defaults
        await _client.PutAsJsonAsync("/api/settings", new { idleMinutes = 8 }, Ct);
        var reset = await _client.GetFromJsonAsync<JsonElement>("/api/settings", Ct);
        Assert.Equal(JsonValueKind.Null, reset.GetProperty("pollSeconds").ValueKind);
        Assert.Equal(3, reset.GetProperty("ignoredDirectories").GetArrayLength());
    }

    [Theory]
    [InlineData("""{ "pollSeconds": 1 }""")]
    [InlineData("""{ "activeMinutes": 0 }""")]
    [InlineData("""{ "ignoredDirectories": ["a/b"] }""")]
    public async Task Settings_InvalidNewFields_Return400(string body)
    {
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsync("/api/settings", content, Ct)).StatusCode);
    }

    [Fact]
    public async Task Events_FirstIsSync()
    {
        await AddAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        using var response = await _client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));

        Assert.Equal("text/event-stream", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("event: sync", await reader.ReadLineAsync(timeout.Token));
        var data = await reader.ReadLineAsync(timeout.Token);
        var payload = JsonDocument.Parse(data!["data: ".Length..]).RootElement;
        Assert.Equal("repo", payload.GetProperty("repositories")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Root_ServesIndex()
    {
        var response = await _client.GetAsync("/", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Git Worktree Monitor", await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("default-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(response.Headers.CacheControl!.NoCache);
    }
}
