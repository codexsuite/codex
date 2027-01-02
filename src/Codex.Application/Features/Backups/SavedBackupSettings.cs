using ShipLean.Backups;

namespace Codex.Application.Features.Backups;

// Destination holds the secret key in the clear, and Passphrase too. When either can't be unprotected (another key
// folder, or none), SecretsReadable is false and both are null. HasSecretKey says one is saved, readable or not.
public sealed record SavedBackupSettings(
    bool Enabled, BackupDestinationConfig Destination, string Cron, int KeepCount, string? Passphrase, int PassphraseGeneration,
    DateTimeOffset PassphraseSetAt, DateTimeOffset UpdatedAt, bool SecretsReadable, bool HasSecretKey)
{
    public override string ToString() =>
        $"SavedBackupSettings {{ Enabled = {Enabled}, Destination = {Destination}, Cron = {Cron}, KeepCount = {KeepCount}, Passphrase = {(Passphrase is null ? "" : "***")}, PassphraseGeneration = {PassphraseGeneration}, PassphraseSetAt = {PassphraseSetAt:O}, UpdatedAt = {UpdatedAt:O}, SecretsReadable = {SecretsReadable}, HasSecretKey = {HasSecretKey} }}";
}
