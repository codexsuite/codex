using Dapper;
using Npgsql;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups;

// The package's run log over backup_run, with the statements of its docs/run-store.md: each method is one atomic
// statement. The package registers this class itself (UseQueuedRuns). Rows are never deleted.
public sealed class BackupRunStore(NpgsqlDataSource dataSource) : IQueuedBackupRunStore
{
    private const string Columns =
        """
        id AS Id, trigger_kind AS TriggerKind, state AS State, scheduled_for AS ScheduledFor, started_at AS StartedAt,
        finished_at AS FinishedAt, requested_by AS RequestedBy, passphrase_generation AS PassphraseGeneration,
        database_object_key AS DatabaseObjectKey, database_bytes AS DatabaseBytes, files_copied AS FilesCopied,
        files_bytes AS FilesBytes, files_missing AS FilesMissing, error AS Error, pruned_at AS PrunedAt, host AS Host,
        destination_id AS DestinationId
        """;

    private const string InsertColumns =
        """
        id, trigger_kind, state, scheduled_for, started_at, finished_at, requested_by, passphrase_generation,
        database_object_key, database_bytes, files_copied, files_bytes, files_missing, error, pruned_at, host, destination_id
        """;

    // Cast, so that a null parameter has a type in INSERT ... SELECT too.
    private const string InsertValues =
        """
        @Id, @TriggerKind, @State, @ScheduledFor::timestamptz, @StartedAt, @FinishedAt::timestamptz, @RequestedBy::text,
        @PassphraseGeneration, @DatabaseObjectKey::text, @DatabaseBytes::bigint, @FilesCopied::integer, @FilesBytes::bigint,
        @FilesMissing::integer, @Error::text, @PrunedAt::timestamptz, @Host, @DestinationId::text
        """;

    private const string Insert = $"INSERT INTO backup_run ({InsertColumns}) VALUES ({InsertValues}) ON CONFLICT DO NOTHING";

    private sealed record RunRow(
        Guid Id, string TriggerKind, string State, DateTimeOffset? ScheduledFor, DateTimeOffset StartedAt,
        DateTimeOffset? FinishedAt, string? RequestedBy, int PassphraseGeneration, string? DatabaseObjectKey,
        long? DatabaseBytes, int? FilesCopied, long? FilesBytes, int? FilesMissing, string? Error, DateTimeOffset? PrunedAt,
        string Host, string? DestinationId);

    public async Task<IReadOnlyList<Guid>> RunningAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT id FROM backup_run WHERE state = 'Running'", cancellationToken: cancellationToken));
        return ids.AsList();
    }

    public Task<int> CloseAbandonedAsync(
        IReadOnlyList<Guid> ids, string error, DateTimeOffset now, CancellationToken cancellationToken) =>
        ExecuteAsync(
            "UPDATE backup_run SET state = 'Failed', error = @error, finished_at = @now WHERE id = ANY(@ids) AND state = 'Running'",
            new { ids = ids.ToArray(), error, now = now.ToUniversalTime() }, cancellationToken);

    public async Task<BackupRefusal?> TryAddRunningAsync(BackupRun run, CancellationToken cancellationToken)
    {
        if (await ExecuteAsync(Insert, Parameters(run), cancellationToken) > 0)
        {
            return null;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var taken = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT count(*) FROM backup_run WHERE scheduled_for = @scheduledFor::timestamptz",
            new { scheduledFor = run.ScheduledFor?.ToUniversalTime() }, cancellationToken: cancellationToken));
        return taken > 0 ? BackupRefusal.OccurrenceTaken : BackupRefusal.Busy;
    }

    public async Task<bool> RecordDatabaseAsync(Guid id, string objectKey, long bytes, CancellationToken cancellationToken) =>
        await ExecuteAsync(
            "UPDATE backup_run SET database_object_key = @objectKey, database_bytes = @bytes WHERE id = @id AND state = 'Running'",
            new { id, objectKey, bytes }, cancellationToken) > 0;

    public async Task<bool> SucceedAsync(Guid id, BackupOutcome outcome, DateTimeOffset now, CancellationToken cancellationToken) =>
        await ExecuteAsync(
            """
            UPDATE backup_run SET state = 'Succeeded', finished_at = @now,
                files_copied = @FilesCopied, files_bytes = @FilesBytes, files_missing = @FilesMissing
            WHERE id = @id AND state = 'Running'
            """,
            new { id, now = now.ToUniversalTime(), outcome.FilesCopied, outcome.FilesBytes, outcome.FilesMissing },
            cancellationToken) > 0;

    public async Task<bool> FailAsync(Guid id, string error, DateTimeOffset now, CancellationToken cancellationToken) =>
        await ExecuteAsync(
            "UPDATE backup_run SET state = 'Failed', error = @error, finished_at = @now WHERE id = @id AND state = 'Running'",
            new { id, error, now = now.ToUniversalTime() }, cancellationToken) > 0;

    public Task<IReadOnlyList<BackupRun>> ClaimPruneAsync(
        string destinationId, int keepCount, DateTimeOffset now, CancellationToken cancellationToken) =>
        QueryAsync(
            $"""
            UPDATE backup_run SET pruned_at = @now
            WHERE pruned_at IS NULL
              AND id IN (
                SELECT id FROM backup_run
                WHERE destination_id = @destinationId AND state IN ('Succeeded', 'Failed')
                  AND database_object_key IS NOT NULL AND pruned_at IS NULL
                ORDER BY started_at DESC, id DESC
                OFFSET @keepCount)
              AND id IS DISTINCT FROM (
                SELECT id FROM backup_run
                WHERE destination_id = @destinationId AND state = 'Succeeded'
                  AND database_object_key IS NOT NULL AND pruned_at IS NULL
                ORDER BY started_at DESC, id DESC
                LIMIT 1)
            RETURNING {Columns}
            """,
            new { destinationId, keepCount, now = now.ToUniversalTime() }, cancellationToken);

    public Task<IReadOnlyList<BackupRun>> RecentAsync(int count, CancellationToken cancellationToken) =>
        QueryAsync(
            $"SELECT {Columns} FROM backup_run WHERE state <> 'Skipped' ORDER BY started_at DESC, id DESC LIMIT @count",
            new { count }, cancellationToken);

    public async Task<BackupRun?> LastSuccessAsync(CancellationToken cancellationToken) =>
        (await QueryAsync(
            $"SELECT {Columns} FROM backup_run WHERE state = 'Succeeded' ORDER BY started_at DESC, id DESC LIMIT 1",
            null, cancellationToken)).SingleOrDefault();

    public async Task<DateTimeOffset?> LatestOccurrenceAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var latest = await connection.ExecuteScalarAsync<DateTime?>(new CommandDefinition(
            "SELECT max(scheduled_for) FROM backup_run", cancellationToken: cancellationToken));
        return latest is { } utc ? new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)) : null;
    }

    public Task RecordSkippedAsync(BackupRun skipped, CancellationToken cancellationToken) =>
        ExecuteAsync(Insert, Parameters(skipped), cancellationToken);

    public async Task<bool> TryAddQueuedAsync(BackupRun run, CancellationToken cancellationToken) =>
        await ExecuteAsync(
            $"""
            INSERT INTO backup_run ({InsertColumns})
            SELECT {InsertValues}
            WHERE NOT EXISTS (SELECT 1 FROM backup_run WHERE state IN ('Queued', 'Running'))
            ON CONFLICT DO NOTHING
            """,
            Parameters(run), cancellationToken) > 0;

    public async Task<BackupRun?> NextQueuedAsync(CancellationToken cancellationToken) =>
        (await QueryAsync(
            $"SELECT {Columns} FROM backup_run WHERE state = 'Queued' ORDER BY started_at, id LIMIT 1",
            null, cancellationToken)).SingleOrDefault();

    public async Task<bool> FailQueuedAsync(Guid id, string error, DateTimeOffset now, CancellationToken cancellationToken) =>
        await ExecuteAsync(
            "UPDATE backup_run SET state = 'Failed', error = @error, finished_at = @now WHERE id = @id AND state = 'Queued'",
            new { id, error, now = now.ToUniversalTime() }, cancellationToken) > 0;

    public async Task<bool> TryStartQueuedAsync(BackupRun running, CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteAsync(
                """
                UPDATE backup_run SET state = 'Running', started_at = @StartedAt, passphrase_generation = @PassphraseGeneration,
                    host = @Host, destination_id = @DestinationId
                WHERE id = @Id AND state = 'Queued' AND NOT EXISTS (SELECT 1 FROM backup_run WHERE state = 'Running')
                """,
                Parameters(running), cancellationToken) > 0;
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            // Another run became Running between the look and the write.
            return false;
        }
    }

    private static object Parameters(BackupRun run) => new
    {
        run.Id,
        TriggerKind = run.Trigger.ToString(),
        State = run.State.ToString(),
        ScheduledFor = run.ScheduledFor?.ToUniversalTime(),
        StartedAt = run.StartedAt.ToUniversalTime(),
        FinishedAt = run.FinishedAt?.ToUniversalTime(),
        run.RequestedBy,
        run.PassphraseGeneration,
        run.DatabaseObjectKey,
        run.DatabaseBytes,
        run.FilesCopied,
        run.FilesBytes,
        run.FilesMissing,
        run.Error,
        PrunedAt = run.PrunedAt?.ToUniversalTime(),
        run.Host,
        run.DestinationId,
    };

    private async Task<int> ExecuteAsync(string sql, object parameters, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
    }

    private async Task<IReadOnlyList<BackupRun>> QueryAsync(string sql, object? parameters, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<RunRow>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
        return rows.Select(ToRun).ToList();
    }

    private static BackupRun ToRun(RunRow row) => new(
        row.Id, Enum.Parse<BackupTriggerKind>(row.TriggerKind), Enum.Parse<BackupRunState>(row.State), row.ScheduledFor,
        row.StartedAt, row.FinishedAt, row.RequestedBy, row.PassphraseGeneration, row.DatabaseObjectKey, row.DatabaseBytes,
        row.FilesCopied, row.FilesBytes, row.FilesMissing, row.Error, row.PrunedAt, row.Host, row.DestinationId);
}
