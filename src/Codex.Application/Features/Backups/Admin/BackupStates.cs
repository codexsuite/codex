namespace Codex.Application.Features.Backups.Admin;

// BackupsDto.State, as the page knows it.
public static class BackupStates
{
    public const string NeedsKeyFolder = "needs_key_folder";
    public const string NotSetUp = "not_set_up";
    public const string Locked = "locked";
    public const string Queued = "queued";
    public const string Waiting = "waiting";
    public const string Running = "running";
    public const string Failing = "failing";
    public const string Overdue = "overdue";
    public const string NeverRun = "never_run";
    public const string Ok = "ok";
}
