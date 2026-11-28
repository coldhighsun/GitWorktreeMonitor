using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Server.Api;

/// <summary>把监控事件转成 Server-Sent Events。</summary>
public static class EventStream
{
    /// <summary>订阅事件直到客户端断开或服务停止。</summary>
    public static IResult Handle(IMonitorService monitor, IHostApplicationLifetime lifetime, HttpContext context) =>
        TypedResults.ServerSentEvents(ReadAsync(monitor, lifetime.ApplicationStopping, context.RequestAborted));

    private static async IAsyncEnumerable<SseItem<object>> ReadAsync(
        IMonitorService monitor, CancellationToken stopping, [EnumeratorCancellation] CancellationToken aborted)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stopping, aborted);
        await using var events = monitor.SubscribeAsync(linked.Token).GetAsyncEnumerator(linked.Token);
        while (true)
        {
            try
            {
                if (!await events.MoveNextAsync())
                    yield break;
            }
            catch (OperationCanceledException)
            {
                yield break;
            }

            yield return ToItem(events.Current);
        }
    }

    private static SseItem<object> ToItem(MonitorEvent item) => item switch
    {
        Synchronized => new(item, "sync"),
        RepositoryUpdated => new(item, "repository"),
        RepositoryRemoved => new(item, "removed"),
        ActivityRecorded => new(item, "activity"),
        AlertRaised => new(item, "alert"),
        _ => throw new InvalidOperationException($"未知事件：{item.GetType().Name}"),
    };
}
