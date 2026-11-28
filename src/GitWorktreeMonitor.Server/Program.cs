using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using GitWorktreeMonitor.Core;
using GitWorktreeMonitor.Server.Api;
using Microsoft.Extensions.FileProviders;

const int DefaultPort = 5199;

string? Argument(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

var portText = Argument("--port");
var port = DefaultPort;
if (portText is not null && (!int.TryParse(portText, out port) || port is < 1 or > 65535))
{
    Console.Error.WriteLine($"无效的端口：{portText}");
    return 1;
}

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port));

var dataDirectory = Argument("--data-dir");
builder.Services.AddWorktreeMonitor(options =>
{
    if (dataDirectory is not null)
        options.DataDirectory = Path.GetFullPath(dataDirectory);
});
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    // Each level of the fork tree takes two JSON levels, so the default depth of 64 is not enough
    options.SerializerOptions.MaxDepth = 512;
});

var app = builder.Build();
var files = new ManifestEmbeddedFileProvider(typeof(Program).Assembly, "wwwroot");

app.UseLocalRequestGuard();
app.Use((context, next) =>
{
    context.Response.Headers.ContentSecurityPolicy = "default-src 'self'";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.CacheControl = "no-cache";
    return next(context);
});
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
app.MapMonitorApi();

try
{
    await app.StartAsync();
}
catch (IOException e)
{
    Console.Error.WriteLine($"无法监听 127.0.0.1:{port}：{e.Message}");
    Console.Error.WriteLine("端口可能已被占用，可用 --port 指定其他端口。");
    return 1;
}

var url = $"http://127.0.0.1:{port}";
Console.WriteLine($"Git Worktree Monitor 已启动：{url}（Ctrl+C 退出）");

if (!args.Contains("--no-browser") && app.Configuration["no-browser"] != "true")
{
    try
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
    {
        Console.WriteLine("无法自动打开浏览器，请手动访问上面的地址。");
    }
}

await app.WaitForShutdownAsync();
return 0;
