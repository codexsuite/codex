using System.Net;
using System.Net.Http.Json;
using Codex.Contracts.Backups;
using Codex.Contracts.Errors;
using Codex.Contracts.Storage;
using Codex.TestSupport.Database;
using Codex.TestSupport.Hosting;
using Codex.WebApi.Tests.Backups.Files;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.EndToEnd;

// The database and the files come back on a server whose key folder is new.
[TestFixture]
public class BackupAfterKeyFolderLossTests
{
    private readonly List<string> _folders = [];

    [OneTimeTearDown]
    public void DeleteFolders()
    {
        foreach (var folder in _folders.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Restore_WhenTheKeyFolderIsLost_ShouldSayLocked()
    {
        var destination = NewFolder();
        var work = NewFolder();
        await using var database = await CodexDatabase.CloneSeedAsync();
        await using (var host = CodexHost.Start(database.ConnectionString, options: NewServer()))
        {
            await using var source = await database.OpenAsync();
            await StoredFiles.AddAsync(source, host.Services.GetRequiredService<IBlobStore>(), "books/a/notes.md", "# notes");
            (await BackupTestRuns.RunAsync(host, destination)).State.ShouldBe(BackupRunState.Succeeded);
        }

        await RestoreGuide.DecryptAsync(destination, work);
        await using var restored = await RestoredDatabase.FromAsync(database.ConnectionString, RestoreGuide.DumpIn(work));
        var server = NewServer() with { Clock = new HurriedClock() };
        await RestoreGuide.RestoreBlobsAsync(destination, server.BlobRoot!);
        await using var db = await restored.OpenAsync();
        await RestoreGuide.SwitchScheduleOffAsync(db);
        await using var started = CodexHost.Start(restored.ConnectionString, options: server);
        using var client = started.CreateClient();
        client.DefaultRequestHeaders.Add("X-Codex-Client", "backup-tests");
        // The row of the run that made the backup.
        await Eventually.TrueAsync(async () =>
            await db.QuerySingleAsync<long>("SELECT count(*) FROM backup_run WHERE state = 'Running'") == 0);

        var locked = await ReadAsync(client);

        (locked.State, locked.CanSave, locked.CanRun).ShouldBe(("locked", true, false));
        locked.Detail.ShouldBe(
            "Codex can't read the saved passphrase with this server's key folder. Type it again and save. No backup runs until then.");
        using var refused = await client.PostAsync("/api/admin/backups/run", null);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await refused.Content.ReadFromJsonAsync<ApiError>())!.Error.ShouldBe("Save the backup settings first.");

        // The guide's last step: a new place, with the passphrase typed again.
        var next = NewFolder();
        using var saved = await client.PutAsJsonAsync(
            "/api/admin/backups",
            new SaveBackupsRequest(
                true,
                new BackupDestinationRequest("folder", null, new BackupFolderRequest(next)),
                "0 2 * * *",
                14,
                BackupTestRuns.Passphrase));
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var pressed = await client.PostAsync("/api/admin/backups/run", null);
        pressed.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var run = await BackupTestRuns.WaitForAsync(
            started, (await pressed.Content.ReadFromJsonAsync<BackupsDto>())!.Runs[0].Id);
        (run.Error, run.State).ShouldBe((null, BackupRunState.Succeeded));
        RestoreGuide.DatabaseBackups(next).ShouldHaveSingleItem();
        (await ReadAsync(client)).State.ShouldBe("ok");
    }

    private static async Task<BackupsDto> ReadAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<BackupsDto>("/api/admin/backups"))!;

    private CodexHostOptions NewServer() => new() { BlobRoot = NewFolder(), KeyFolder = NewFolder() };

    private string NewFolder()
    {
        var folder = BackupTestRuns.NewFolder();
        _folders.Add(folder);
        return folder;
    }
}
