namespace Codex.Contracts.Backups;

// A null Passphrase keeps the saved one. Every member is nullable so that the server words the refusal.
public sealed record SaveBackupsRequest(
    bool? Enabled, BackupDestinationRequest? Destination, string? Cron, int? Keep, string? Passphrase)
{
    public override string ToString() =>
        $"SaveBackupsRequest {{ Enabled = {Enabled}, Destination = {Destination}, Cron = {Cron}, Keep = {Keep}, Passphrase = {(Passphrase is null ? "" : "***")} }}";
}
