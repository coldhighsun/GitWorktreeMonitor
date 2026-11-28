using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Core.Monitoring;
using GitWorktreeMonitor.Git;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GitWorktreeMonitor.Core;

/// <summary>Registers monitoring into any host (web server or client application).</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IMonitorService"/> and its background task.</summary>
    public static IServiceCollection AddWorktreeMonitor(this IServiceCollection services, Action<MonitorOptions>? configure = null)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(_ =>
        {
            var options = new MonitorOptions();
            configure?.Invoke(options);
            return options;
        });
        services.AddSingleton(_ => new GitRunner());
        services.AddSingleton<RepositoryReader>();
        services.AddSingleton(provider => new MonitorService(
            provider.GetRequiredService<MonitorOptions>(),
            provider.GetRequiredService<RepositoryReader>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<MonitorService>>()));
        services.AddSingleton<IMonitorService>(provider => provider.GetRequiredService<MonitorService>());
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<MonitorService>());
        return services;
    }
}
