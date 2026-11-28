namespace GitWorktreeMonitor.Core.Monitoring;

/// <summary>合并密集信号：静默一段时间后触发，持续有信号时也不超过最长延迟。</summary>
public sealed class Debouncer : IDisposable
{
    private readonly Lock _gate = new();
    private readonly TimeSpan _quiet;
    private readonly TimeSpan _maxDelay;
    private readonly Func<Task> _action;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private DateTimeOffset? _pendingSince;
    private bool _disposed;

    /// <summary>创建防抖器。</summary>
    public Debouncer(TimeSpan quiet, TimeSpan maxDelay, Func<Task> action, TimeProvider time)
    {
        (_quiet, _maxDelay, _action, _time) = (quiet, maxDelay, action, time);
        _timer = time.CreateTimer(_ => Fire(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>记录一次信号。</summary>
    public void Signal()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            var now = _time.GetUtcNow();
            _pendingSince ??= now;
            var deadline = _pendingSince.Value + _maxDelay - now;
            var due = deadline < _quiet ? deadline : _quiet;
            _timer.Change(due > TimeSpan.Zero ? due : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer.Dispose();
        }
    }

    private void Fire()
    {
        lock (_gate)
        {
            if (_disposed || _pendingSince is null)
                return;
            _pendingSince = null;
        }

        // 回调自行处理异常
        _ = _action();
    }
}
