namespace Codex.Contracts.Backups;

// The answer of "Test connection", also for a test that failed.
public sealed record BackupTestDto(bool Ok, string Message);
