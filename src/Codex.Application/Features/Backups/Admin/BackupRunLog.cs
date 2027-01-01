using ShipLean.Backups;

namespace Codex.Application.Features.Backups.Admin;

// The newest runs, newest first, and whether some process holds the backup lock for the newest one that isn't queued.
public sealed record BackupRunLog(IReadOnlyList<BackupRun> Recent, bool LockHeld)
{
    // The newest run that has started.
    public BackupRun? Newest => Recent.FirstOrDefault(run => run.State != BackupRunState.Queued);

    // Marked Running, but its process is gone: the worker marks it failed within minutes.
    public BackupRun? Stopped => !LockHeld && Newest is { State: BackupRunState.Running } newest ? newest : null;

    public bool IsRunning => LockHeld && Newest is { State: BackupRunState.Running };

    public bool HasQueued => Recent.Any(run => run.State == BackupRunState.Queued);
}
