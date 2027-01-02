namespace Codex.Contracts.Backups;

// A null SecretKey keeps the saved one, "" clears it, and no access key ID always clears it.
public sealed record BackupS3Request(
    string? Region, string? EndpointUrl, string? Bucket, string? Prefix, bool? ForcePathStyle, string? AccessKeyId, string? SecretKey)
{
    // Without the endpoint URL too: one can carry a user name and password.
    public override string ToString() =>
        $"BackupS3Request {{ Region = {Region}, Bucket = {Bucket}, Prefix = {Prefix}, ForcePathStyle = {ForcePathStyle}, AccessKeyId = {AccessKeyId}, SecretKey = {(SecretKey is null ? "" : "***")} }}";
}
