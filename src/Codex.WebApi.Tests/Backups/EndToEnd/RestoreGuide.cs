using System.Diagnostics;
using Codex.Application.Storage;
using Codex.WebApi.Tests.Backups.Files;
using Dapper;
using Npgsql;

namespace Codex.WebApi.Tests.Backups.EndToEnd;

// The steps an admin takes, over a folder destination: decrypt and unpack the database backup, restore the stored files,
// switch the schedule off.
public static class RestoreGuide
{
    private const string PassphraseVariable = "CODEX_BACKUP_PASSPHRASE";

    // The one database backup at the destination, decrypted and unpacked into work: database.dump and folders/.
    public static async Task DecryptAsync(string destination, string work)
    {
        var backup = DatabaseBackups(destination).ShouldHaveSingleItem();
        var archive = Path.Combine(work, "backup.tar");
        var decrypted = await RestoreProcess.RunAsync(
            new Dictionary<string, string> { [PassphraseVariable] = BackupTestRuns.Passphrase },
            "decrypt-backup", "--in", backup, "--out", archive);
        decrypted.Exit.ShouldBe(0, decrypted.Error);

        using var tar = Process.Start(new ProcessStartInfo("tar", ["-xf", archive, "-C", work]) { RedirectStandardError = true })!;
        var error = await tar.StandardError.ReadToEndAsync();
        await tar.WaitForExitAsync();
        tar.ExitCode.ShouldBe(0, error);
    }

    public static IReadOnlyList<string> DatabaseBackups(string destination)
    {
        var folder = Path.Combine(destination, "database");
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories) : [];
    }

    public static string DumpIn(string work) => Path.Combine(work, "database.dump");

    // The AI key ring from the unpacked archive, into the folder the new server reads.
    public static void CopyKeys(string work, string keyFolder)
    {
        var keys = Directory.GetFiles(Path.Combine(work, "folders", "codex-keys"));
        keys.ShouldNotBeEmpty();
        Directory.CreateDirectory(keyFolder);
        foreach (var key in keys)
        {
            File.Copy(key, Path.Combine(keyFolder, Path.GetFileName(key)));
        }
    }

    public static async Task RestoreBlobsAsync(string destination, string blobRoot)
    {
        var restored = await RestoreProcess.RunAsync(
            new Dictionary<string, string>
            {
                [PassphraseVariable] = BackupTestRuns.Passphrase,
                [StorageServices.BlobRootKey] = blobRoot,
            },
            "restore-blobs", "--in", destination);
        restored.Exit.ShouldBe(0, restored.Error + restored.Output);
    }

    // The restore guide's two statements, run before the app starts.
    public static async Task SwitchScheduleOffAsync(NpgsqlConnection db)
    {
        await db.ExecuteAsync("UPDATE backup_settings SET enabled = false;");
        await db.ExecuteAsync(
            "UPDATE backup_run SET state = 'Failed', finished_at = now(), error = 'Left behind by a restore.' WHERE state = 'Queued';");
    }
}
