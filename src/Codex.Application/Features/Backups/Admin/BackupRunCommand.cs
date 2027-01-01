using Agoda.IoC.Core;
using Codex.Contracts;
using Codex.Contracts.Backups;
using Codex.Contracts.Errors;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups.Admin;

// "Back up now": queues a run for the worker.
[RegisterPerRequest]
public sealed class BackupRunCommand(
    IBackupSettings settings, BackupRunReader runReader, IBackupTrigger trigger, ICurrentUser currentUser, BackupsQuery query)
{
    private const string AlreadyRunning = "A backup is already running.";
    private const string NotSaved = "Save the backup settings first.";

    public async Task<BackupsDto> RunAsync(CancellationToken cancellationToken)
    {
        if (!settings.HasKeyFolder)
        {
            throw ApiException.NotConfigured(BackupStatusWords.NeedsKeyFolder);
        }

        var log = await runReader.ReadAsync(cancellationToken);
        if (log.IsRunning || log.HasQueued)
        {
            throw ApiException.Conflict(AlreadyRunning);
        }

        if (log.Stopped is not null)
        {
            throw ApiException.Conflict("The last backup stopped before it finished. The worker clears it within a few minutes.");
        }

        // The trigger throws when the secrets can't be read.
        if (await settings.ReadAsync(cancellationToken) is not { SecretsReadable: true })
        {
            throw ApiException.Conflict(NotSaved);
        }

        var result = await trigger.RequestAsync(
            BackupTriggerKind.Manual, currentUser.Id.ToString(), scheduledFor: null, cancellationToken);
        return result.Refusal switch
        {
            null => await query.ReadAsync(cancellationToken),
            BackupRefusal.Busy => throw ApiException.Conflict(AlreadyRunning),
            BackupRefusal.NotConfigured => throw ApiException.Conflict(NotSaved),
            var refusal => throw new InvalidOperationException($"A queued run can't be refused as {refusal}."),
        };
    }
}
