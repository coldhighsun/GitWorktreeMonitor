namespace GitWorktreeMonitor.Server.Api;

/// <summary>Accepts only requests addressed to the local machine and rejects cross-origin writes (DNS rebinding and CSRF protection).</summary>
public static class LocalRequestGuard
{
    /// <summary>Adds the guard to the pipeline.</summary>
    public static IApplicationBuilder UseLocalRequestGuard(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (IsAllowed(context.Request))
                return next(context);

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        });

    private static bool IsAllowed(HttpRequest request)
    {
        var host = request.Host.Host;
        if (host != "127.0.0.1" && !host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return false;

        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            return true;

        var origin = request.Headers.Origin.ToString();
        return origin.Length == 0
            || origin.Equals($"{request.Scheme}://{request.Host.Value}", StringComparison.OrdinalIgnoreCase);
    }
}
