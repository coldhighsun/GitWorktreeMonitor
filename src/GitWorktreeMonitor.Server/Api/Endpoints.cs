using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Server.Api;

/// <summary>Request to add a repository.</summary>
public sealed record AddRepositoryRequest(string? Path);

/// <summary>Request to set the base branch.</summary>
public sealed record SetBaseBranchRequest(string? BaseBranch);

/// <summary>HTTP API; only converts parameters, all logic lives in <see cref="IMonitorService"/>.</summary>
public static class Endpoints
{
    /// <summary>Maps all endpoints.</summary>
    public static void MapMonitorApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");
        api.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (MonitorException e)
            {
                return Error(e.Text);
            }
        });

        api.MapGet("/version", () => new { version = AppVersion.Current });
        api.MapGet("/about", () => new
        {
            version = AppVersion.Current,
            author = AppVersion.Author,
            repositoryUrl = AppVersion.RepositoryUrl,
            license = AppVersion.License,
            copyright = AppVersion.Copyright,
        });

        api.MapGet("/update", (UpdateChecker checker) =>
            new { available = checker.Available is not null, latest = checker.Available?.Latest, url = checker.Available?.Url });

        api.MapGet("/repos", (IMonitorService monitor) => monitor.GetRepositories());

        api.MapPost("/repos", async (AddRepositoryRequest request, IMonitorService monitor, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Path))
                return Error(UiText.Of(TextCodes.RepoPathRequired));

            var repository = await monitor.AddRepositoryAsync(request.Path, ct);
            return Results.Created($"/api/repos/{repository.Id}", repository);
        });

        api.MapDelete("/repos/{id}", async (string id, IMonitorService monitor, CancellationToken ct) =>
            await monitor.RemoveRepositoryAsync(id, ct) ? Results.NoContent() : Results.NotFound());

        api.MapPatch("/repos/{id}", async (string id, SetBaseBranchRequest request, IMonitorService monitor, CancellationToken ct) =>
            await monitor.SetBaseBranchAsync(id, request.BaseBranch, ct) is { } repository
                ? Results.Ok(repository)
                : Results.NotFound());

        api.MapPatch("/worktrees/{id}", async (string id, SetBaseBranchRequest request, IMonitorService monitor, CancellationToken ct) =>
            await monitor.SetWorktreeBaseAsync(id, request.BaseBranch, ct) is { } repository
                ? Results.Ok(repository)
                : Results.NotFound());

        api.MapGet("/repos/{id}/timeline", (string id, int? limit, IMonitorService monitor) =>
            monitor.GetTimeline(id, Math.Clamp(limit ?? 200, 1, 2000)));

        api.MapGet("/worktrees/{id}/diff", async (string id, string path, string? scope, IMonitorService monitor, CancellationToken ct) =>
        {
            var parsed = DiffScope.Uncommitted;
            if (scope is not null && (!Enum.TryParse(scope, true, out parsed) || !Enum.IsDefined(parsed)))
                return Error(UiText.Of(TextCodes.DiffInvalidScope));

            return await monitor.GetDiffAsync(id, path, parsed, ct) is { } diff ? Results.Ok(diff) : Results.NotFound();
        });

        api.MapGet("/settings", (IMonitorService monitor) => monitor.GetSettings());

        api.MapPut("/settings", async (MonitorSettings settings, IMonitorService monitor, CancellationToken ct) =>
        {
            await monitor.UpdateSettingsAsync(settings, ct);
            return Results.Ok(monitor.GetSettings());
        });

        api.MapGet("/events", EventStream.Handle);
    }

    private static IResult Error(UiText text) => Results.BadRequest(new { error = text });
}
