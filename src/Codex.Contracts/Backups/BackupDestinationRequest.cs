namespace Codex.Contracts.Backups;

public sealed record BackupDestinationRequest(string? Provider, BackupS3Request? S3, BackupFolderRequest? Folder);
