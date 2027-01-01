using Codex.Application.Features.Ai.Integrations;
using Microsoft.Extensions.Logging;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups;

// The package's view of the saved settings; it registers this class itself (UseConfigReader). Null only when nothing is
// saved. Settings whose secrets can't be read throw, and the error is logged here once for each save: the package logs
// only an exception's type, so a worker with the wrong key folder would otherwise say nothing useful.
public sealed class BackupConfigReader(IBackupSettings settings, ILogger<BackupConfigReader> logger) : IBackupConfigReader
{
    private const string Unreadable =
        "The saved backup settings can't be read with this server's key folder. Set " + AiSettings.DataProtectionDirKey
        + " to the same folder on the web app and the worker.";

    private readonly Lock _gate = new();
    private DateTimeOffset? _logged;

    public async Task<BackupConfig?> ReadAsync(CancellationToken cancellationToken)
    {
        var saved = await settings.ReadAsync(cancellationToken);
        if (saved is null)
        {
            return null;
        }

        if (saved is not { SecretsReadable: true, Passphrase: { } passphrase })
        {
            LogOnce(saved.UpdatedAt);
            throw new InvalidOperationException(Unreadable);
        }

        return new BackupConfig(
            saved.Enabled, saved.Destination, saved.Cron, saved.KeepCount, IncludeFiles: true, passphrase,
            saved.PassphraseGeneration, saved.UpdatedAt);
    }

    private void LogOnce(DateTimeOffset updatedAt)
    {
        lock (_gate)
        {
            if (_logged == updatedAt)
            {
                return;
            }

            _logged = updatedAt;
        }

        logger.LogError("{Problem}", Unreadable);
    }
}
