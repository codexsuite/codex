namespace Codex.Contracts.Backups;

// Result is queued, running, done or failed.
public sealed record BackupRunDto(
    Guid Id, DateTimeOffset StartedAt, string StartedLabel, bool Scheduled, string? By, string Result, string? Took,
    string? Size, string? Files, int PassphraseNumber, bool Deleted, string? Message);
