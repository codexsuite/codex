using Codex.Contracts.Backups;
using Codex.Core;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups.Admin;

// A schedule in words, with the next times it comes. A bad one has only its error.
public static class BackupScheduleViews
{
    private const int NextShown = 3;

    public static BackupScheduleDto From(string cron, IBackupCron schedule, DateTimeOffset now)
    {
        var preview = schedule.Preview(cron, now, NextShown);
        return preview.Valid
            ? new BackupScheduleDto(cron, null, preview.Description, preview.NextRuns.Select(DisplayDate.Format).ToList())
            : new BackupScheduleDto(cron, preview.Error, null, []);
    }
}
