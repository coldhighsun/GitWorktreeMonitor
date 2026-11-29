using System.CommandLine;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using GitWorktreeMonitor.Core;
using GitWorktreeMonitor.Server;
using GitWorktreeMonitor.Server.Api;
using Microsoft.Extensions.FileProviders;

const int DefaultPort = 5199;
var text = new ConsoleText(CultureInfo.CurrentUICulture);

var portOption = new Option<int>("--port")
{
    Description = text.PortDescription(DefaultPort),
    DefaultValueFactory = _ => DefaultPort,
};
portOption.Validators.Add(result =>
{
    // The built-in conversion error already reports a value that is not a number
    if (result.Tokens.Count == 1 && int.TryParse(result.Tokens[0].Value, out var value) && value is < 1 or > 65535)
        result.AddError(text.InvalidPort(result.Tokens[0].Value));
});
var dataDirOption = new Option<string?>("--data-dir") { Description = text.DataDirDescription };
var noBrowserOption = new Option<bool>("--no-browser") { Description = text.NoBrowserDescription };

var noUpdateCheckOption = new Option<bool>("--no-update-check") { Description = text.NoUpdateCheckDescription };

var rootCommand = new RootCommand(text.AppDescription) { portOption, dataDirOption, noBrowserOption, noUpdateCheckOption };
// Other arguments (such as --urls or --contentRoot) are ASP.NET Core configuration, passed on to the host builder
rootCommand.TreatUnmatchedTokensAsErrors = false;
// Print the version without the "+sha" build metadata
for (var i = 0; i < rootCommand.Options.Count; i++)
{
    if (rootCommand.Options[i] is VersionOption)
        rootCommand.Options[i] = new VersionOption { Action = new VersionAction() };
}

rootCommand.SetAction(async (parseResult, cancellationToken) =>
{
    var port = parseResult.GetValue(portOption);
    var dataDirectory = parseResult.GetValue(dataDirOption);
    var noBrowser = parseResult.GetValue(noBrowserOption);
    var checkForUpdate = !parseResult.GetValue(noUpdateCheckOption)
        && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GWM_NO_UPDATE_CHECK"));

    var builder = WebApplication.CreateBuilder(args);
    builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
    builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port));

    builder.Services.AddWorktreeMonitor(options =>
    {
        if (dataDirectory is not null)
            options.DataDirectory = Path.GetFullPath(dataDirectory);
    });
    builder.Services.ConfigureHttpJsonOptions(options =>
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

    builder.Services.AddHttpClient<UpdateChecker>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(5);
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"GitWorktreeMonitor/{GitWorktreeMonitor.Server.AppVersion.Current}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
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
        Console.Error.WriteLine(text.ListenFailed(port, e.Message));
        Console.Error.WriteLine(text.PortInUseHint);
        return 1;
    }

    var url = $"http://127.0.0.1:{port}";
    Console.WriteLine(text.Started(url));

    if (!noBrowser && app.Configuration["no-browser"] != "true")
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            Console.WriteLine(text.BrowserFailed);
        }
    }

    if (checkForUpdate && app.Configuration["no-update-check"] != "true")
    {
        // Fire and forget: a slow or unreachable GitHub must not delay anything
        var checker = app.Services.GetRequiredService<UpdateChecker>();
        var current = GitWorktreeMonitor.Server.AppVersion.Current;
        _ = Task.Run(async () =>
        {
            try
            {
                if (await checker.CheckAsync(current, cancellationToken) is { } update)
                    Console.WriteLine(text.UpdateAvailable(current, update.Latest, update.Url));
            }
            catch (OperationCanceledException)
            {
            }
        }, cancellationToken);
    }

    await app.WaitForShutdownAsync(cancellationToken);
    return 0;
});

return await rootCommand.Parse(args).InvokeAsync();

/// <summary>Prints the application version for --version.</summary>
file sealed class VersionAction : System.CommandLine.Invocation.SynchronousCommandLineAction
{
    public override int Invoke(ParseResult parseResult)
    {
        Console.WriteLine(GitWorktreeMonitor.Server.AppVersion.Current);
        return 0;
    }
}
