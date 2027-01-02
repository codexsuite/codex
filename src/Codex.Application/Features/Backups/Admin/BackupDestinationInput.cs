using Codex.Contracts.Backups;
using Codex.Contracts.Errors;
using ShipLean.Backups;
using ShipLean.Backups.Rules;

namespace Codex.Application.Features.Backups.Admin;

// The destination a save or a test sent, checked and normalised by the package's rules, then its keys against what is
// saved. A null secret key stays null: a save keeps the saved one and a test fills it in.
public static class BackupDestinationInput
{
    private const string NoDestination = "Choose where backups go: an S3 bucket or a folder.";

    public static BackupDestinationConfig Check(BackupDestinationRequest? request, SavedBackupSettings? saved)
    {
        var checkedDestination = BackupSettingsRules.Destination(Config(request));
        if (checkedDestination.Error is { } error)
        {
            throw ApiException.Validation(error.Message);
        }

        var destination = checkedDestination.Value!;
        CheckKeys(destination.S3, saved);
        return destination;
    }

    // The package's rules throw on a missing block and word an unknown provider differently.
    private static BackupDestinationConfig Config(BackupDestinationRequest? request) => request switch
    {
        { Provider: BackupDestinationConfig.S3Provider, S3: { } s3 } => new BackupDestinationConfig(
            BackupDestinationConfig.S3Provider,
            new S3DestinationConfig(
                s3.Region ?? string.Empty, s3.EndpointUrl, s3.Bucket ?? string.Empty, s3.Prefix ?? string.Empty,
                s3.ForcePathStyle ?? false, s3.AccessKeyId, s3.SecretKey)),
        { Provider: BackupDestinationConfig.FolderProvider, Folder: { } folder } => new BackupDestinationConfig(
            BackupDestinationConfig.FolderProvider, null, new FolderDestinationConfig(folder.Path ?? string.Empty)),
        _ => throw ApiException.Validation(NoDestination),
    };

    private static void CheckKeys(S3DestinationConfig? s3, SavedBackupSettings? saved)
    {
        if (s3 is not { AccessKeyId: not null, SecretKey: null })
        {
            return;
        }

        if (saved is not { HasSecretKey: true })
        {
            throw ApiException.Validation("Enter the secret key that goes with this access key ID.");
        }

        if (!saved.SecretsReadable)
        {
            throw ApiException.Validation("Type the secret key again: the saved one can't be read.");
        }
    }
}
