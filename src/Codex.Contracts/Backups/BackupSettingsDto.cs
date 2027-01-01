namespace Codex.Contracts.Backups;

public sealed record BackupSettingsDto(
    bool Enabled, BackupDestinationDto Destination, int Keep, int PassphraseNumber, string PassphraseSetLabel, string SavedLabel);
