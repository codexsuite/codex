using Agoda.IoC.Core;
using Amazon;
using Codex.Contracts.Backups;
using Codex.Core;
using Dapper;
using Npgsql;
using ShipLean.Backups;
using ShipLean.Backups.Rules;

namespace Codex.Application.Features.Backups.Admin;

// The whole of the backups page: how backups stand, what is saved, and the newest runs.
[RegisterPerRequest]
public sealed class BackupsQuery(
    IBackupSettings settings, BackupRunReader runReader, IBackupRunStore runs, IBackupCron cron, NpgsqlDataSource dataSource,
    TimeProvider clock)
{
    // What the form starts with before anything is saved.
    private const string DefaultCron = "0 2 * * *";

    private static readonly IReadOnlyList<BackupRegionDto> Regions = RegionEndpoint.EnumerableAllRegions
        .Select(region => new BackupRegionDto(region.SystemName, region.DisplayName))
        .OrderBy(region => region.Name, StringComparer.Ordinal)
        .ToList();

    private sealed record UserName(Guid Id, string DisplayName);

    public async Task<BackupsDto> ReadAsync(CancellationToken cancellationToken)
    {
        var saved = await settings.ReadAsync(cancellationToken);
        var log = await runReader.ReadAsync(cancellationToken);
        var lastSuccess = await runs.LastSuccessAsync(cancellationToken);
        var names = await NamesAsync(log.Recent, cancellationToken);
        var now = clock.GetUtcNow();
        var schedule = BackupScheduleViews.From(saved?.Cron ?? DefaultCron, cron, now);
        var (state, detail) = Status(saved, log, lastSuccess, schedule.Next.Count > 0 ? schedule.Next[0] : null, names, now);
        // A request can still wait behind a scheduled run that started after it.
        var canRun = log.Stopped is null && !log.HasQueued
            && state is BackupStates.Failing or BackupStates.Overdue or BackupStates.NeverRun or BackupStates.Ok;

        return new BackupsDto(
            state,
            detail,
            settings.HasKeyFolder,
            canRun,
            saved is null ? null : Settings(saved, now),
            schedule,
            Regions,
            log.Recent
                .Select(run => BackupRunViews.From(run, run.Id == log.Stopped?.Id, Name(run, names), clock))
                .ToList());
    }

    // The first that matches wins.
    private (string State, string Detail) Status(
        SavedBackupSettings? saved, BackupRunLog log, BackupRun? lastSuccess, string? next, IReadOnlyDictionary<Guid, string> names,
        DateTimeOffset now)
    {
        if (log.IsRunning)
        {
            var running = log.Newest!;
            return (BackupStates.Running, BackupStatusWords.Running(Ago(running), Name(running, names)));
        }

        if (!settings.HasKeyFolder)
        {
            return (BackupStates.NeedsKeyFolder, BackupStatusWords.NeedsKeyFolder);
        }

        if (saved is null)
        {
            return (BackupStates.NotSetUp, BackupStatusWords.NotSetUp);
        }

        if (!saved.SecretsReadable)
        {
            return (BackupStates.Locked, BackupStatusWords.Locked(saved.HasSecretKey));
        }

        if (log.Recent.Count > 0 && log.Recent[0] is { State: BackupRunState.Queued } queued)
        {
            return now - queued.StartedAt > BackupHealthRule.QueueGrace
                ? (BackupStates.Waiting, BackupStatusWords.Waiting(Ago(queued)))
                : (BackupStates.Queued, BackupStatusWords.Queued(Ago(queued), Name(queued, names)));
        }

        var health = BackupHealthRule.Compute(
            new BackupScheduleState(saved.Enabled, saved.Cron, saved.UpdatedAt), log.Recent, log.LockHeld, lastSuccess, cron, now);
        var lastSuccessAgo = lastSuccess is null ? null : Ago(lastSuccess);
        return health switch
        {
            BackupHealth.Failing => (
                BackupStates.Failing,
                BackupStatusWords.Failing(log.Stopped is null ? log.Newest?.Error : BackupStatusWords.Stopped, lastSuccessAgo)),
            BackupHealth.Overdue => (BackupStates.Overdue, BackupStatusWords.Overdue(lastSuccessAgo)),
            BackupHealth.NeverRun => (BackupStates.NeverRun, BackupStatusWords.NeverRun(saved.Enabled, next)),
            BackupHealth.Ok => (
                BackupStates.Ok,
                BackupStatusWords.Ok(lastSuccessAgo!, lastSuccess!.FilesMissing ?? 0, saved.Enabled, next)),
            _ => throw new InvalidOperationException($"Unexpected backup health: {health}."),
        };
    }

    private string Ago(BackupRun run) => DisplayDate.Relative(run.StartedAt, clock);

    private BackupSettingsDto Settings(SavedBackupSettings saved, DateTimeOffset now)
    {
        var s3 = saved.Destination.S3;
        var folder = saved.Destination.Folder;
        var destination = new BackupDestinationDto(
            saved.Destination.Provider,
            s3 is null
                ? null
                : new BackupS3Dto(
                    s3.Region, s3.EndpointUrl, s3.Bucket, s3.Prefix, s3.ForcePathStyle, s3.AccessKeyId, saved.HasSecretKey),
            folder is null ? null : new BackupFolderDto(folder.Path));

        return new BackupSettingsDto(
            saved.Enabled,
            destination,
            saved.KeepCount,
            saved.PassphraseGeneration,
            DisplayDate.ShortDay(saved.PassphraseSetAt, now, clock.LocalTimeZone),
            DisplayDate.ShortDay(saved.UpdatedAt, now, clock.LocalTimeZone));
    }

    private static string? Name(BackupRun run, IReadOnlyDictionary<Guid, string> names) =>
        Guid.TryParse(run.RequestedBy, out var id) ? names.GetValueOrDefault(id) : null;

    private async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(
        IReadOnlyList<BackupRun> recent, CancellationToken cancellationToken)
    {
        var ids = recent
            .Select(run => Guid.TryParse(run.RequestedBy, out var id) ? id : (Guid?)null)
            .OfType<Guid>()
            .Distinct()
            .ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, string>();
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var users = await connection.QueryAsync<UserName>(new CommandDefinition(
            "SELECT id AS Id, display_name AS DisplayName FROM app_user WHERE id = ANY(@ids)",
            new { ids }, cancellationToken: cancellationToken));
        return users.ToDictionary(user => user.Id, user => user.DisplayName);
    }
}
