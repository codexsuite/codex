using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Codex.Application.Features.Print.Render;
using Codex.Application.Storage;
using Codex.Contracts;
using Codex.Contracts.Backups;
using Codex.Contracts.Storage;
using Codex.TestSupport.Database;
using Codex.TestSupport.Hosting;
using Codex.WebApi.Tests.Backups.Files;
using Codex.WebApi.Tests.Print;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using ShipLean.Backups;
using ShipLean.Backups.Schedule;

namespace Codex.WebApi.Tests.Backups.EndToEnd;

// The web app and its workers as processes of their own, on one database and one set of folders.
[TestFixture]
public class BackupAcrossProcessesTests
{
    // The seed's figure has a row and never had a file.
    private const string SeedKeyWithoutFile = "seed/players-guide/fallen-world-map.png";

    // Slow enough that the run copies files faster than they arrive.
    private static readonly TimeSpan BetweenUploads = TimeSpan.FromMilliseconds(250);

    private ClonedDatabase _database = null!;
    private string _blobs = null!;
    private string _destination = null!;

    [SetUp]
    public async Task CreateServerAsync()
    {
        _database = await CodexDatabase.CloneSeedAsync();
        _blobs = BackupTestRuns.NewFolder();
        _destination = BackupTestRuns.NewFolder();
    }

    [TearDown]
    public async Task DeleteServerAsync()
    {
        await _database.DisposeAsync();
        Directory.Delete(_blobs, recursive: true);
        Directory.Delete(_destination, recursive: true);
    }

    [Test]
    public async Task Backup_WhenWebAndTwoWorkersRun_ShouldRunOnce()
    {
        var stalled = new StalledBlobStore(new LocalDiskBlobStore(_blobs), SeedKeyWithoutFile);
        await using var web = Start(CodexRole.Web);
        await using var first = Start(CodexRole.Worker, services => services.AddSingleton<IBlobStore>(stalled));
        await BackupTestRuns.SaveFolderSettingsAsync(web, _destination);
        try
        {
            var runId = await PressAsync(web);
            // The first worker is now mid-run. The second starts here, so the queued row can't be its own.
            await stalled.Reached;
            await using var second = Start(CodexRole.Worker);

            var refused = await second.Services.GetRequiredService<InProcessBackupTrigger>().RequestAsync(
                BackupTriggerKind.Scheduled, null, TimeProvider.System.GetUtcNow(), CancellationToken.None);

            refused.Refusal.ShouldBe(BackupRefusal.Busy);
            stalled.Release();
            var run = await BackupTestRuns.WaitForAsync(web, runId);
            (run.Error, run.State).ShouldBe((null, BackupRunState.Succeeded));
            // Longer than two of the queue's polls, so that both workers have looked again.
            await using var db = await _database.OpenAsync();
            await BackupTestRuns.HoldsForAsync(TimeSpan.FromSeconds(6), async () =>
            {
                // The refused request may be noted as Skipped, which is a run that never ran.
                (await db.QueryAsync<Guid>("SELECT id FROM backup_run WHERE state <> 'Skipped'"))
                    .ShouldHaveSingleItem().ShouldBe(runId);
                RestoreGuide.DatabaseBackups(_destination).ShouldHaveSingleItem();
            });
        }
        finally
        {
            // Before the hosts stop, which would otherwise wait for the held run.
            stalled.Release();
        }
    }

    [Test]
    public async Task Backup_WhenTheWorkerComesLater_ShouldRunWhatIsQueued()
    {
        await using var web = Start(CodexRole.Web);
        await BackupTestRuns.SaveFolderSettingsAsync(web, _destination);
        var runId = await PressAsync(web);
        await using var db = await _database.OpenAsync();

        await BackupTestRuns.HoldsForAsync(TimeSpan.FromSeconds(6), async () =>
        {
            (await db.QuerySingleAsync<string>("SELECT state FROM backup_run")).ShouldBe("Queued");
            RestoreGuide.DatabaseBackups(_destination).ShouldBeEmpty();
        });
        await using var worker = Start(CodexRole.Worker);

        var run = await BackupTestRuns.WaitForAsync(web, runId);
        (run.Error, run.State).ShouldBe((null, BackupRunState.Succeeded));
        RestoreGuide.DatabaseBackups(_destination).ShouldHaveSingleItem();
    }

    [Test]
    public async Task Backup_WhenWritingGoesOn_ShouldHoldEveryFileItsRowsName()
    {
        await using var web = Start(CodexRole.Web);
        await using var worker = Start(CodexRole.Worker);
        await BackupTestRuns.SaveFolderSettingsAsync(web, _destination);
        using var client = web.CreateClient();
        var uploaded = 0;
        await UploadAsync(client, uploaded++);
        await UploadAsync(client, uploaded++);

        var runId = await PressAsync(web);
        var finished = BackupTestRuns.WaitForAsync(web, runId);
        while (!finished.IsCompleted)
        {
            await UploadAsync(client, uploaded++);
            await Task.WhenAny(finished, Task.Delay(BetweenUploads));
        }

        var run = await finished;
        (run.Error, run.State, run.FilesMissing).ShouldBe((null, BackupRunState.Succeeded, 1));
        var work = BackupTestRuns.NewFolder();
        var restoredBlobs = BackupTestRuns.NewFolder();
        try
        {
            await RestoreGuide.DecryptAsync(_destination, work);
            await using var restored = await RestoredDatabase.FromAsync(_database.ConnectionString, RestoreGuide.DumpIn(work));
            await RestoreGuide.RestoreBlobsAsync(_destination, restoredBlobs);
            await using var then = await restored.OpenAsync();
            await using var now = await _database.OpenAsync();
            var named = await StoredFiles.KeysAsync(then);

            // Rows were written after the database was copied, so the writing did overlap the backup.
            (await StoredFiles.KeysAsync(now)).Count.ShouldBeGreaterThan(named.Count);
            named.ShouldContain(SeedKeyWithoutFile);
            named.Count.ShouldBeGreaterThan(2);
            var blobs = new LocalDiskBlobStore(restoredBlobs);
            foreach (var key in named.Where(k => k != SeedKeyWithoutFile))
            {
                (await StoredFiles.ReadAsync(blobs, key)).Bytes.ShouldBe(
                    (await StoredFiles.ReadAsync(web.Services.GetRequiredService<IBlobStore>(), key)).Bytes, key);
            }
        }
        finally
        {
            Directory.Delete(work, recursive: true);
            Directory.Delete(restoredBlobs, recursive: true);
        }
    }

    private static async Task<Guid> PressAsync(CodexHost web)
    {
        using var client = web.CreateClient();
        client.DefaultRequestHeaders.Add("X-Codex-Client", "backup-tests");
        using var response = await client.PostAsync("/api/admin/backups/run", null);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return (await response.Content.ReadFromJsonAsync<BackupsDto>())!.Runs[0].Id;
    }

    // A new picture each time: a file of its own, and renditions of its own.
    private static async Task UploadAsync(HttpClient client, int number)
    {
        var file = new ByteArrayContent(TestImages.Photo(40 + number, 30));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        using var form = new MultipartFormDataContent { { file, "file", $"picture-{number}.png" } };
        using var response = await client.PostAsync($"/api/books/{SeedIds.Books.PlayersGuide}/assets", form);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    // The folders belong to the test, not to whichever host stops first.
    private CodexHost Start(string role, Action<IServiceCollection>? services = null) => CodexHost.Start(
        _database.ConnectionString,
        services,
        options: new CodexHostOptions { Role = role, BlobRoot = _blobs, DeletesFolders = false });
}
