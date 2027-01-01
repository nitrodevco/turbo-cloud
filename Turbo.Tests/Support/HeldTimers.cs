namespace Turbo.Tests.Support;

/// <summary>
/// The system's clock with timers that fire only when the test says so, for work a service does a
/// moment later: a <see cref="ManualTimeProvider"/>'s timers are the system's, and fire by themselves.
/// </summary>
public sealed class HeldTimers : TimeProvider
{
    private readonly List<(TimerCallback Callback, object? State)> _held = [];

    public override ITimer CreateTimer(
        TimerCallback callback,
        object? state,
        TimeSpan dueTime,
        TimeSpan period
    )
    {
        lock (_held)
            _held.Add((callback, state));

        return new Held();
    }

    /// <summary>Fires every timer made so far; how many there were.</summary>
    public int Fire()
    {
        List<(TimerCallback Callback, object? State)> due;

        lock (_held)
        {
            due = [.. _held];
            _held.Clear();
        }

        foreach (var (callback, state) in due)
            callback(state);

        return due.Count;
    }

    private sealed class Held : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose() { }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
