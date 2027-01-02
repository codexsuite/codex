namespace Codex.Contracts.Backups;

// The secret key is never sent; HasSecretKey says one is saved.
public sealed record BackupS3Dto(
    string Region, string? EndpointUrl, string Bucket, string Prefix, bool ForcePathStyle, string? AccessKeyId, bool HasSecretKey);
