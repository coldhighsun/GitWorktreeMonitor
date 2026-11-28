namespace GitWorktreeMonitor.Server.Api;

/// <summary>只接受发给本机地址的请求，并拒绝跨源写操作（防 DNS 重绑定与 CSRF）。</summary>
public static class LocalRequestGuard
{
    /// <summary>加入管道。</summary>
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
