using System.Runtime.CompilerServices;
using System.Threading.Channels;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>Fans events out to subscribers; a slow subscriber loses its backlog and gets the full state instead.</summary>
public sealed class EventBroadcaster(Func<IReadOnlyList<RepositorySnapshot>> snapshot)
{
    private const int Capacity = 1000;
    private readonly Lock _gate = new();
    private readonly List<Channel<MonitorEvent>> _subscribers = [];

    /// <summary>Publishes an event.</summary>
    public void Publish(MonitorEvent item)
    {
        lock (_gate)
        {
            foreach (var channel in _subscribers)
            {
                if (channel.Writer.TryWrite(item))
                    continue;

                while (channel.Reader.TryRead(out _))
                {
                }

                channel.Writer.TryWrite(new Synchronized(snapshot()));
            }
        }
    }

    /// <summary>Ends all subscriptions.</summary>
    public void Complete()
    {
        lock (_gate)
        {
            foreach (var channel in _subscribers)
                channel.Writer.TryComplete();
        }
    }

    /// <summary>Subscribes to events; the first one is the full state.</summary>
    public async IAsyncEnumerable<MonitorEvent> SubscribeAsync([EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateBounded<MonitorEvent>(Capacity);
        lock (_gate)
        {
            channel.Writer.TryWrite(new Synchronized(snapshot()));
            _subscribers.Add(channel);
        }

        try
        {
            await foreach (var item in channel.Reader.ReadAllAsync(ct))
                yield return item;
        }
        finally
        {
            lock (_gate)
                _subscribers.Remove(channel);
        }
    }
}
