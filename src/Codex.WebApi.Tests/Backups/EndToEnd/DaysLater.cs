namespace Codex.WebApi.Tests.Backups.EndToEnd;

// The system clock, days ahead, with real timers: a server that comes up after its scheduled time has passed.
public sealed class DaysLater(int days) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => System.GetUtcNow().AddDays(days);
}
