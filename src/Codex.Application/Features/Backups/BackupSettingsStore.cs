using Agoda.IoC.Core;
using Dapper;
using Npgsql;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups;

// IBackupSettings over the one row of backup_settings.
[RegisterSingleton]
public sealed class BackupSettingsStore(NpgsqlDataSource dataSource, BackupSecrets secrets, TimeProvider clock) : IBackupSettings
{
    private sealed record SettingsRow(
        bool Enabled, string Provider, string? S3Region, string? S3EndpointUrl, string? S3Bucket, string? S3Prefix,
        bool? S3ForcePathStyle, string? S3AccessKeyId, string? S3SecretKey, string? FolderPath, string Cron, int KeepCount,
        string Passphrase, int PassphraseGeneration, DateTimeOffset PassphraseSetAt, DateTimeOffset UpdatedAt);

    public bool HasKeyFolder => secrets.HasKeyFolder;

    public async Task<SavedBackupSettings?> ReadAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<SettingsRow>(new CommandDefinition(
            """
            SELECT enabled AS Enabled, provider AS Provider, s3_region AS S3Region, s3_endpoint_url AS S3EndpointUrl,
                s3_bucket AS S3Bucket, s3_prefix AS S3Prefix, s3_force_path_style AS S3ForcePathStyle,
                s3_access_key_id AS S3AccessKeyId, s3_secret_key AS S3SecretKey, folder_path AS FolderPath, cron AS Cron,
                keep_count AS KeepCount, passphrase AS Passphrase, passphrase_generation AS PassphraseGeneration,
                passphrase_set_at AS PassphraseSetAt, updated_at AS UpdatedAt
            FROM backup_settings WHERE id = 1
            """,
            cancellationToken: cancellationToken));
        return row is null ? null : ToSettings(row);
    }

    public async Task SaveAsync(
        bool enabled, BackupDestinationConfig destination, string cron, int keepCount, string? newPassphrase,
        CancellationToken cancellationToken)
    {
        var s3 = destination.Provider == BackupDestinationConfig.S3Provider ? destination.S3 : null;
        var hasAccessKey = !string.IsNullOrEmpty(s3?.AccessKeyId);
        var parameters = new
        {
            enabled,
            provider = destination.Provider,
            s3Region = s3?.Region,
            s3EndpointUrl = s3?.EndpointUrl,
            s3Bucket = s3?.Bucket,
            s3Prefix = s3?.Prefix,
            s3ForcePathStyle = s3?.ForcePathStyle,
            s3AccessKeyId = s3?.AccessKeyId,
            keepSecretKey = hasAccessKey && s3!.SecretKey is null,
            s3SecretKey = hasAccessKey && !string.IsNullOrEmpty(s3!.SecretKey) ? secrets.Protect(s3.SecretKey) : null,
            folderPath = destination.Provider == BackupDestinationConfig.FolderProvider ? destination.Folder?.Path : null,
            cron,
            keepCount,
            newPassphrase = newPassphrase is not null,
            passphrase = newPassphrase is null ? null : secrets.Protect(newPassphrase),
            now = clock.GetUtcNow(),
        };

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "SELECT id FROM backup_settings WHERE id = 1 FOR UPDATE", transaction: transaction, cancellationToken: cancellationToken));
        // The kept passphrase is read into the new row too: Postgres checks NOT NULL before it sees the conflict. Two
        // first saves meet in ON CONFLICT, where the second counts on from the first's generation.
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO backup_settings AS saved (
                id, enabled, provider, s3_region, s3_endpoint_url, s3_bucket, s3_prefix, s3_force_path_style,
                s3_access_key_id, s3_secret_key, folder_path, cron, keep_count, passphrase, passphrase_generation,
                passphrase_set_at, updated_at)
            VALUES (
                1, @enabled, @provider, @s3Region::text, @s3EndpointUrl::text, @s3Bucket::text, @s3Prefix::text,
                @s3ForcePathStyle::boolean, @s3AccessKeyId::text, @s3SecretKey::text, @folderPath::text, @cron, @keepCount,
                COALESCE(@passphrase::text, (SELECT passphrase FROM backup_settings WHERE id = 1)), 1, @now, @now)
            ON CONFLICT (id) DO UPDATE SET
                enabled = excluded.enabled,
                provider = excluded.provider,
                s3_region = excluded.s3_region,
                s3_endpoint_url = excluded.s3_endpoint_url,
                s3_bucket = excluded.s3_bucket,
                s3_prefix = excluded.s3_prefix,
                s3_force_path_style = excluded.s3_force_path_style,
                s3_access_key_id = excluded.s3_access_key_id,
                s3_secret_key = CASE WHEN @keepSecretKey THEN saved.s3_secret_key ELSE excluded.s3_secret_key END,
                folder_path = excluded.folder_path,
                cron = excluded.cron,
                keep_count = excluded.keep_count,
                passphrase = COALESCE(@passphrase::text, saved.passphrase),
                passphrase_generation = saved.passphrase_generation + CASE WHEN @newPassphrase THEN 1 ELSE 0 END,
                passphrase_set_at = CASE WHEN @newPassphrase THEN excluded.passphrase_set_at ELSE saved.passphrase_set_at END,
                updated_at = excluded.updated_at
            """,
            parameters, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }

    private SavedBackupSettings ToSettings(SettingsRow row)
    {
        var passphrase = secrets.Unprotect(row.Passphrase);
        var secretKey = row.S3SecretKey is null ? null : secrets.Unprotect(row.S3SecretKey);
        var readable = passphrase is not null && (row.S3SecretKey is null || secretKey is not null);
        if (!readable)
        {
            (passphrase, secretKey) = (null, null);
        }

        var destination = row.Provider == BackupDestinationConfig.S3Provider
            ? new BackupDestinationConfig(
                row.Provider,
                new S3DestinationConfig(
                    row.S3Region ?? "", row.S3EndpointUrl, row.S3Bucket ?? "", row.S3Prefix ?? "", row.S3ForcePathStyle ?? false,
                    row.S3AccessKeyId, secretKey))
            : new BackupDestinationConfig(row.Provider, null, new FolderDestinationConfig(row.FolderPath ?? ""));

        return new SavedBackupSettings(
            row.Enabled, destination, row.Cron, row.KeepCount, passphrase, row.PassphraseGeneration, row.PassphraseSetAt,
            row.UpdatedAt, readable, row.S3SecretKey is not null);
    }
}
