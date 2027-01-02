using ShipLean.Backups;

namespace Codex.Application.Features.Backups;

// Codex's names for the backup package: CODEX_BACKUP_TEMP, CODEX_BACKUP_PG_DUMP and CODEX_BACKUP_PASSPHRASE.
public static class CodexBackups
{
    public static readonly BackupsOptions Options = new("codex", "Codex", "CODEX_BACKUP_") { FilesName = "files" };

    // One constant for the file source and the restore commands: nothing notices when they differ.
    public const FileCopyMode FilesMode = FileCopyMode.OneObjectPerFile;
}
