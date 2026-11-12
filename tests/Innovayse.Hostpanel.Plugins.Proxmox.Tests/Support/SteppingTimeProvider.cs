namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// A clock that only moves when the code under test waits: every timer fires at once and the clock jumps forward by the
/// time the timer was asked to wait. A test of a bounded wait therefore runs in no real time and still sees the
/// deadline pass.
/// </summary>
internal sealed class SteppingTimeProvider : TimeProvider
{
    /// <summary>The moment the clock shows.</summary>
    private DateTimeOffset _now;

    /// <summary>Initializes the clock.</summary>
    /// <param name="start">The moment the clock starts at.</param>
    public SteppingTimeProvider(DateTimeOffset start)
    {
        _now = start;
    }

    /// <summary>Gets how much time the code under test waited in total.</summary>
    public TimeSpan Waited { get; private set; }

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow()
    {
        return _now;
    }

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (dueTime != Timeout.InfiniteTimeSpan)
        {
            _now += dueTime;
            Waited += dueTime;
            callback(state);
        }

        return new FiredTimer();
    }

    /// <summary>A timer that has already fired and has nothing left to do.</summary>
    private sealed class FiredTimer : ITimer
    {
        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            return false;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }
}
