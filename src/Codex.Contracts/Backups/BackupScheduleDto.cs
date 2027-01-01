namespace Codex.Contracts.Backups;

// A bad schedule has an Error, no Text and no Next.
public sealed record BackupScheduleDto(string Cron, string? Error, string? Text, IReadOnlyList<string> Next);
