using GitWorktreeMonitor.Core.Monitoring;
using Microsoft.Extensions.Time.Testing;

namespace GitWorktreeMonitor.Core.Tests;

public class DebouncerTests
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan Max = TimeSpan.FromSeconds(2);
    private readonly FakeTimeProvider _time = new();
    private int _fired;

    private Debouncer Create() => new(Quiet, Max, () => { _fired++; return Task.CompletedTask; }, _time);

    private void Advance(int milliseconds) => _time.Advance(TimeSpan.FromMilliseconds(milliseconds));

    [Fact]
    public void Debouncer_CoalescesBursts()
    {
        using var debouncer = Create();

        debouncer.Signal();
        Advance(300);
        debouncer.Signal();
        Advance(499);
        Assert.Equal(0, _fired);
        Advance(1);
        Assert.Equal(1, _fired);
        Advance(5000);
        Assert.Equal(1, _fired);
    }

    [Fact]
    public void Debouncer_FiresByMaxDelayUnderContinuousSignals()
    {
        using var debouncer = Create();

        for (var i = 0; i < 20; i++)
        {
            debouncer.Signal();
            Advance(100);
        }

        Assert.Equal(1, _fired);
        debouncer.Signal();
        Advance(500);
        Assert.Equal(2, _fired);
    }

    [Fact]
    public void Debouncer_DisposedDoesNotFire()
    {
        var debouncer = Create();
        debouncer.Signal();
        debouncer.Dispose();
        debouncer.Signal();

        Advance(5000);

        Assert.Equal(0, _fired);
    }
}
