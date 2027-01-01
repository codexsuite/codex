using System.Security.Cryptography;
using Agoda.IoC.Core;
using Codex.Contracts.Backups;
using Codex.Contracts.Errors;
using Microsoft.Extensions.Logging;
using ShipLean.Backups;
using ShipLean.Backups.Rules;

namespace Codex.Application.Features.Backups.Admin;

[RegisterPerRequest]
public sealed class BackupSettingsCommands(
    IBackupSettings settings, BackupSettingsRules rules, BackupsQuery query, ILogger<BackupSettingsCommands> logger)
{
    private const string KeyFolderNotWritable =
        "Codex can't write to the key folder. Check that CODEX_DATA_PROTECTION_DIR is a folder the app can write to.";

    public async Task<BackupsDto> SaveAsync(SaveBackupsRequest? request, CancellationToken cancellationToken)
    {
        if (!settings.HasKeyFolder)
        {
            throw ApiException.NotConfigured(BackupStatusWords.NeedsKeyFolder);
        }

        var saved = await settings.ReadAsync(cancellationToken);
        var destination = BackupDestinationInput.Check(request?.Destination, saved);
        if (request is not { Enabled: { } enabled, Cron: { } cron, Keep: { } keep })
        {
            throw ApiException.Validation("Send enabled, cron and keep with every save.");
        }

        var schedule = rules.Cron(cron);
        Refuse(schedule.Error);
        Refuse(BackupSettingsRules.KeepCount(keep).Error);
        // A saved passphrase that can be read is kept; otherwise one has to be sent.
        if (request.Passphrase is not null || saved is not { SecretsReadable: true })
        {
            Refuse(BackupSettingsRules.Passphrase(request.Passphrase).Error);
        }

        try
        {
            await settings.SaveAsync(enabled, destination, schedule.Value!, keep, request.Passphrase, cancellationToken);
        }
        catch (Exception unusable) when (unusable is IOException or UnauthorizedAccessException or CryptographicException)
        {
            logger.LogError(unusable, "{Problem}", KeyFolderNotWritable);
            throw ApiException.NotConfigured(KeyFolderNotWritable);
        }

        return await query.ReadAsync(cancellationToken);
    }

    private static void Refuse(BackupSettingsError? error)
    {
        if (error is not null)
        {
            throw ApiException.Validation(error.Message);
        }
    }
}
