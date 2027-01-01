using Agoda.IoC.Core;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups.Admin;

[RegisterSingleton]
public sealed class BackupRunReader(IBackupRunStore runs, IBackupLock backupLock)
{
    private const int Shown = 20;

    public async Task<BackupRunLog> ReadAsync(CancellationToken cancellationToken)
    {
        var log = new BackupRunLog(await runs.RecentAsync(Shown, cancellationToken), LockHeld: false);
        if (log.Newest is not { State: BackupRunState.Running } running)
        {
            return log;
        }

        if (await backupLock.IsHeldAsync(cancellationToken))
        {
            return log with { LockHeld = true };
        }

        // The run may have finished between the two looks. A different Running row is a run that has just started.
        var again = new BackupRunLog(await runs.RecentAsync(Shown, cancellationToken), LockHeld: false);
        return again.Stopped is { } stopped && stopped.Id != running.Id ? again with { LockHeld = true } : again;
    }
}
