using ShipLean.Backups.Schedule;

namespace Codex.WebApi.Tests.Backups.EndToEnd;

// The system clock, except that the worker's once-a-minute wait ends twenty times sooner. Every other timer, the package's
// safety limits among them, keeps its length.
public sealed class HurriedClock : TimeProvider
{
    private const int Speed = 20;

    public override DateTimeOffset GetUtcNow() => System.GetUtcNow();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        System.CreateTimer(callback, state, Sooner(dueTime), Sooner(period));

    private static TimeSpan Sooner(TimeSpan wait) => wait == BackupScheduleService.PollInterval ? wait / Speed : wait;
}
