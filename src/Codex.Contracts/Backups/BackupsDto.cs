namespace Codex.Contracts.Backups;

// GET /api/admin/backups, and the answer of a save and of a run. Every sentence and label is worded by the server.
// State is needs_key_folder, not_set_up, locked, queued, waiting, running, failing, overdue, never_run or ok.
public sealed record BackupsDto(
    string State, string Detail, bool CanSave, bool CanRun, BackupSettingsDto? Settings, BackupScheduleDto Schedule,
    IReadOnlyList<BackupRegionDto> Regions, IReadOnlyList<BackupRunDto> Runs);
