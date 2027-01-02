using System.Net;
using System.Net.Http.Json;
using Codex.Contracts;
using Codex.Contracts.Backups;
using Codex.Contracts.Errors;
using Codex.TestSupport.Fixtures;
using Codex.TestSupport.Hosting;
using Dapper;
using Microsoft.Extensions.Time.Testing;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Admin;

// POST /api/admin/backups/run: refused on a web host that only queues, and run to the end where one process does both.
[TestFixture]
public class BackupsRunTests : ApiFixture
{
    private const string AlreadyRunning = "A backup is already running.";
    private const string NotSaved = "Save the backup settings first.";

    private readonly FakeTimeProvider _clock = new(TimeProvider.System.GetUtcNow());

    protected override CodexHostOptions HostOptions => new() { Clock = _clock };

    [Test, Order(1)]
    public async Task Run_WhenPressed_ShouldBackUpToTheFolder()
    {
        var folder = BackupTestRuns.NewFolder();
        try
        {
            var save = await Client.PutAsJsonAsync("/api/admin/backups", new SaveBackupsRequest(
                false, new BackupDestinationRequest("folder", null, new BackupFolderRequest(folder)), "0 2 * * *", 14,
                BackupTestRuns.Passphrase));
            save.StatusCode.ShouldBe(HttpStatusCode.OK);

            var response = await Client.PostAsync("/api/admin/backups/run", null);

            response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
            var queued = (await response.Content.ReadFromJsonAsync<BackupsDto>())!;
            queued.State.ShouldBe("queued");
            var asked = queued.Runs.ShouldHaveSingleItem();
            asked.Result.ShouldBe("queued");
            asked.Scheduled.ShouldBeFalse();
            asked.By.ShouldNotBeNull();

            // The worker looks at the queue again once the clock has moved.
            _clock.Advance(TimeSpan.FromSeconds(3));
            var run = await BackupTestRuns.WaitForAsync(Host, asked.Id);

            run.Error.ShouldBeNull();
            run.RequestedBy.ShouldBe(SeedIds.Users.Jd.ToString());
            File.Exists(Path.Combine(folder, run.DatabaseObjectKey!)).ShouldBeTrue();
            var page = (await Client.GetFromJsonAsync<BackupsDto>("/api/admin/backups"))!;
            page.Runs.ShouldHaveSingleItem().Result.ShouldBe("done");
            page.State.ShouldBe("ok");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test, Order(2)]
    public async Task Run_WhenOneIsQueuedOrRunning_ShouldBe409()
    {
        await using var backups = await BackupAdminHost.StartAsync(ConnectionString);
        await backups.SaveAsync();

        var first = await backups.Client.PostAsync("/api/admin/backups/run", null);
        first.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await RefusalAsync(backups)).ShouldBe(AlreadyRunning);

        await using (var connection = await OpenDatabaseAsync())
        {
            await connection.ExecuteAsync("UPDATE backup_run SET state = 'Running'");
        }

        await using var lease = await backups.HoldLockAsync();
        (await RefusalAsync(backups)).ShouldBe(AlreadyRunning);
    }

    [Test, Order(3)]
    public async Task Run_WhenAStoppedRunIsStillMarkedRunning_ShouldBe409()
    {
        await using var backups = await BackupAdminHost.StartAsync(ConnectionString);
        await backups.SaveAsync();
        await backups.RunningAsync(TimeSpan.FromMinutes(1));

        (await RefusalAsync(backups))
            .ShouldBe("The last backup stopped before it finished. The worker clears it within a few minutes.");
    }

    [Test, Order(4)]
    public async Task Run_WhenNothingIsSavedOrItCannotBeRead_ShouldBe409()
    {
        await using var backups = await BackupAdminHost.StartAsync(ConnectionString);
        (await RefusalAsync(backups)).ShouldBe(NotSaved);

        await backups.SaveAsync();
        await using var other = BackupAdminHost.Another(ConnectionString, backups.Clock);

        (await RefusalAsync(other)).ShouldBe(NotSaved);
        (await other.ReadAsync()).Runs.ShouldBeEmpty();
    }

    [Test, Order(5)]
    public async Task Run_WhenThereIsNoKeyFolder_ShouldBe503()
    {
        await using var backups = await BackupAdminHost.StartAsync(ConnectionString, new CodexHostOptions { HasKeyFolder = false });

        var response = await backups.Client.PostAsync("/api/admin/backups/run", null);

        var error = await response.ReadApiErrorAsync(HttpStatusCode.ServiceUnavailable);
        error.Code.ShouldBe(ApiErrorCodes.NotConfigured);
        error.Error.ShouldStartWith("Backups need a key folder");
    }

    private static async Task<string> RefusalAsync(BackupAdminHost backups)
    {
        var response = await backups.Client.PostAsync("/api/admin/backups/run", null);

        var error = await response.ReadApiErrorAsync(HttpStatusCode.Conflict);
        error.Code.ShouldBe(ApiErrorCodes.Conflict);
        return error.Error;
    }
}
