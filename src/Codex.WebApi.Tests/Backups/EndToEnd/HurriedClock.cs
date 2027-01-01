namespace Codex.WebApi.Tests.Backups.EndToEnd;

// The system clock with timers that fire twenty times sooner, so that the worker's once-a-minute looks take seconds.
public sealed class HurriedClock : TimeProvider
{
    private const int Speed = 20;

    public override DateTimeOffset GetUtcNow() => System.GetUtcNow();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        System.CreateTimer(callback, state, Sooner(dueTime), Sooner(period));

    private static TimeSpan Sooner(TimeSpan wait) => wait == Timeout.InfiniteTimeSpan ? wait : wait / Speed;
}
