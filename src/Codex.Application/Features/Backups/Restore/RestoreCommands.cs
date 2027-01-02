using Codex.Application.Storage;
using Microsoft.Extensions.Configuration;
using ShipLean.Backups;
using ShipLean.Backups.Cli;

namespace Codex.Application.Features.Backups.Restore;

// `decrypt-backup` and `restore-blobs` from Codex's own image. Program hands them the arguments before it builds the
// app, so they never start it or touch the database: their settings are environment variables only.
public static class RestoreCommands
{
    public static bool Handles(string verb) => BackupCli.Handles(verb);

    public static Task<int> RunAsync(string[] args) => BackupCli.RunAsync(
        args, Console.In, Console.Out, Console.Error, new ConfigurationBuilder().AddEnvironmentVariables().Build(),
        new BackupCliOptions(
            CodexBackups.Options, configuration => new BlobFileTarget(configuration), StorageServices.BlobRootKey,
            CodexBackups.FilesMode));
}
