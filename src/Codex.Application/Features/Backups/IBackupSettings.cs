using ShipLean.Backups;

namespace Codex.Application.Features.Backups;

// The saved backup settings. Secrets are stored protected (BackupSecrets).
public interface IBackupSettings
{
    // False when CODEX_DATA_PROTECTION_DIR isn't set: nothing can be saved or read, and no backup runs.
    bool HasKeyFolder { get; }

    // Null until something was saved. With a saved row and no key folder it answers the row with SecretsReadable false.
    Task<SavedBackupSettings?> ReadAsync(CancellationToken cancellationToken);

    // One transaction. A null SecretKey in the destination keeps the saved one, "" clears it. A destination with no access
    // key ID clears the secret, whatever SecretKey says. A null newPassphrase keeps the saved one; a new one adds 1 to
    // PassphraseGeneration. Sets UpdatedAt. Checks nothing: the caller has.
    Task SaveAsync(
        bool enabled, BackupDestinationConfig destination, string cron, int keepCount, string? newPassphrase,
        CancellationToken cancellationToken);
}
