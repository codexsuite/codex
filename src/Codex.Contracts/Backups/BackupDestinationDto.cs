namespace Codex.Contracts.Backups;

// Provider is "s3" or "folder", and only that provider's block is set.
public sealed record BackupDestinationDto(string Provider, BackupS3Dto? S3, BackupFolderDto? Folder);
