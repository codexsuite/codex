using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Codex.Application.Features.Ai.Providers;
using Codex.Application.Features.Backups;
using Codex.Application.Features.Print.Render;
using Codex.Application.Network;
using Codex.Contracts;
using Codex.Contracts.Ai.Integrations;
using Codex.Contracts.Auth;
using Codex.Contracts.Backups;
using Codex.Contracts.Manuscript;
using Codex.Contracts.Print;
using Codex.TestSupport.Database;
using Codex.TestSupport.Hosting;
using Codex.WebApi.Features.Auth;
using Codex.WebApi.Tests.AiIntegrations;
using Codex.WebApi.Tests.Auth;
using Codex.WebApi.Tests.Print;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.EndToEnd;

// A server is backed up, lost and restored onto a new database and new folders, by the restore guide's steps.
[TestFixture]
public class BackupRestoreTests
{
    private const string AiKey = "sk-made-up-RESTORE0123456789";

    private readonly List<string> _folders = [];

    [TearDown]
    public void DeleteFolders()
    {
        foreach (var folder in _folders.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }

        _folders.Clear();
    }

    [Test]
    public async Task Restore_WhenTheServerIsLost_ShouldBringEverythingBack()
    {
        var destination = NewFolder();
        var image = TestImages.Photo(120, 80);
        var manuscriptUrl = $"/api/books/{SeedIds.Books.PlayersGuide}/manuscript";
        string cookie;
        Guid assetId;
        Guid integrationId;
        Guid runId;
        ManuscriptDto manuscript;
        var work = NewFolder();
        string connectionString;

        // The old server, which is gone once this block ends: its database, its blob folder and its key folder.
        await using (var database = await CodexDatabase.CloneSeedAsync())
        await using (var host = StartHost(database.ConnectionString, NewServer(), new FakeAiProviders()))
        {
            connectionString = database.ConnectionString;
            using var client = AuthClient.Create(host);
            using var signedIn = await client.LoginAsync(TestUsers.JdEmail, TestUsers.DevPassword);
            signedIn.EnsureSuccessStatusCode();
            cookie = signedIn.Headers.GetValues("Set-Cookie")
                .Single(c => c.StartsWith(AuthServices.CookieName + "=", StringComparison.Ordinal))
                .Split(';')[0];

            assetId = await UploadAsync(client, image);
            using var created = await client.PostAsJsonAsync(
                "/api/ai/integrations",
                new CreateAiIntegrationRequest(AiIntegrationKinds.OpenAiCompatible, "My gateway", "https://llm.example.test/v1", AiKey, null));
            created.StatusCode.ShouldBe(HttpStatusCode.OK);
            integrationId = (await created.Content.ReadFromJsonAsync<AiIntegrationDto>())!.Id;
            manuscript = (await client.GetFromJsonAsync<ManuscriptDto>(manuscriptUrl))!;
            manuscript.Scenes.ShouldContain(s => s.Body.Length > 0);

            await SaveScheduledAsync(host, destination);
            runId = await PressAsync(client);
            (await BackupTestRuns.WaitForAsync(host, runId)).State.ShouldBe(BackupRunState.Succeeded);
        }

        await RestoreGuide.DecryptAsync(destination, work);
        await using var restored = await RestoredDatabase.FromAsync(connectionString, RestoreGuide.DumpIn(work));
        var server = NewServer();
        RestoreGuide.CopyKeys(work, server.KeyFolder!);
        await RestoreGuide.RestoreBlobsAsync(destination, server.BlobRoot!);
        await using var db = await restored.OpenAsync();
        await RestoreGuide.SwitchScheduleOffAsync(db);
        (await StateOfAsync(db, runId)).ShouldBe("Running");

        // The web app alone first, so that nothing closes the row of the run that made the backup before it is read.
        var providers = new FakeAiProviders();
        await using (var web = StartHost(restored.ConnectionString, server with { Role = CodexRole.Web, DeletesFolders = false }, providers))
        {
            using var anonymous = AuthClient.Create(web);
            (await anonymous.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var oldSession = AuthClient.Create(web);
            oldSession.DefaultRequestHeaders.Add("Cookie", cookie);
            (await oldSession.GetFromJsonAsync<MeDto>("/api/auth/me"))!.Id.ShouldBe(SeedIds.Users.Jd);
            using var client = await AuthClient.SignedInAsync(web, TestUsers.JdEmail, TestUsers.DevPassword);

            var restoredManuscript = (await client.GetFromJsonAsync<ManuscriptDto>(manuscriptUrl))!;
            restoredManuscript.Scenes.ShouldBe(manuscript.Scenes);
            using var download = await client.GetAsync($"/api/assets/{assetId}");
            download.StatusCode.ShouldBe(HttpStatusCode.OK);
            download.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
            (await download.Content.ReadAsByteArrayAsync()).ShouldBe(image);
            using var tested = await client.PostAsync($"/api/ai/integrations/{integrationId}/test", null);
            tested.StatusCode.ShouldBe(HttpStatusCode.OK);
            providers.LastConnection.ApiKey.ShouldBe(AiKey);

            var page = (await client.GetFromJsonAsync<BackupsDto>("/api/admin/backups"))!;
            var stopped = page.Runs.ShouldHaveSingleItem();
            (stopped.Id, stopped.Result, stopped.Message).ShouldBe((runId, "failed", "The backup stopped before it finished."));
            page.Settings!.Enabled.ShouldBeFalse();
        }

        // With a worker, the next backup goes to a new place, as the guide says.
        await using var whole = StartHost(restored.ConnectionString, server with { Clock = new HurriedClock() }, new FakeAiProviders());
        var next = NewFolder();
        await ClosedAsync(db, runId);
        await BackupTestRuns.SaveFolderSettingsAsync(whole, next, passphrase: null);
        using var again = await AuthClient.SignedInAsync(whole, TestUsers.JdEmail, TestUsers.DevPassword);
        var second = await BackupTestRuns.WaitForAsync(whole, await PressAsync(again));
        // The one file missing is the seed figure's, which never had one.
        (second.Error, second.State, second.FilesMissing).ShouldBe((null, BackupRunState.Succeeded, 1));
        RestoreGuide.DatabaseBackups(next).ShouldHaveSingleItem();
    }

    [Test]
    public async Task Restore_WhenTheScheduleIsSwitchedOffFirst_ShouldStartNoRun()
    {
        var destination = NewFolder();
        var work = NewFolder();
        await using var database = await CodexDatabase.CloneSeedAsync();
        var old = NewServer();
        await using (var host = StartHost(database.ConnectionString, old, new FakeAiProviders()))
        {
            await SaveScheduledAsync(host, destination);
            var run = await BackupTestRuns.WaitForAsync(host, (await BackupTestRuns.RequestAsync(host)).Id);
            run.State.ShouldBe(BackupRunState.Succeeded);
        }

        await RestoreGuide.DecryptAsync(destination, work);
        var server = NewServer();
        RestoreGuide.CopyKeys(work, server.KeyFolder!);
        server = server with { Clock = new DaysLater(3), DeletesFolders = false };

        // Without the guide's statements this server would back up at once, so what follows can see a run.
        await using (var untouched = await RestoredDatabase.FromAsync(database.ConnectionString, RestoreGuide.DumpIn(work)))
        await using (var db = await untouched.OpenAsync())
        await using (var host = StartHost(untouched.ConnectionString, server, new FakeAiProviders()))
        {
            var scheduled = await FirstAsync(db, "SELECT id FROM backup_run WHERE trigger_kind = 'Scheduled' AND state <> 'Skipped'");
            await BackupTestRuns.WaitForAsync(host, scheduled);
            await ClosedAsync(db, await FirstAsync(db, "SELECT id FROM backup_run WHERE trigger_kind = 'Manual'"));
            var queued = (await BackupTestRuns.RequestAsync(host)).Id;
            (await BackupTestRuns.WaitForAsync(host, queued)).State.ShouldBe(BackupRunState.Succeeded);
        }

        await using var restored = await RestoredDatabase.FromAsync(database.ConnectionString, RestoreGuide.DumpIn(work));
        await using var guided = await restored.OpenAsync();
        var waiting = Guid.CreateVersion7();
        await guided.ExecuteAsync(
            """
            INSERT INTO backup_run (id, trigger_kind, state, started_at, passphrase_generation, host)
            VALUES (@waiting, 'Manual', 'Queued', now(), 1, 'old-server')
            """,
            new { waiting });
        await RestoreGuide.SwitchScheduleOffAsync(guided);
        var rows = await CountAsync(guided);
        var backups = RestoreGuide.DatabaseBackups(destination).Count;

        await using var started = StartHost(restored.ConnectionString, server, new FakeAiProviders());

        // Longer than the queue's poll; the schedule looks as soon as the host starts.
        await BackupTestRuns.HoldsForAsync(TimeSpan.FromSeconds(8), async () =>
        {
            (await CountAsync(guided)).ShouldBe(rows);
            (await StateOfAsync(guided, waiting)).ShouldBe("Failed");
        });
        RestoreGuide.DatabaseBackups(destination).Count.ShouldBe(backups);
    }

    private static CodexHost StartHost(string connectionString, CodexHostOptions options, FakeAiProviders providers) =>
        CodexHost.Start(
            connectionString,
            TestUser.Anonymous,
            services =>
            {
                services.AddSingleton<IAiProviders>(providers);
                services.AddSingleton<IHostResolver>(new FixedHostResolver(new Dictionary<string, string>()));
            },
            options);

    // On, and not due for about half a day.
    private static Task SaveScheduledAsync(CodexHost host, string destination) =>
        host.Services.GetRequiredService<IBackupSettings>().SaveAsync(
            true,
            BackupTestRuns.Folder(destination),
            $"0 {(TimeProvider.System.GetUtcNow().Hour + 12) % 24} * * *",
            14,
            BackupTestRuns.Passphrase,
            CancellationToken.None);

    private static async Task<Guid> UploadAsync(HttpClient client, byte[] image)
    {
        var file = new ByteArrayContent(image);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        using var form = new MultipartFormDataContent { { file, "file", "cover.png" } };
        using var response = await client.PostAsync($"/api/books/{SeedIds.Books.PlayersGuide}/assets", form);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await response.Content.ReadFromJsonAsync<AssetDto>())!.Id;

        // Settled, so that the renditions are in the backup too.
        await Eventually.TrueAsync(async () =>
            (await client.GetFromJsonAsync<AssetDto>($"/api/assets/{id}/info"))!.Status != "processing");
        return id;
    }

    private static async Task<Guid> PressAsync(HttpClient client)
    {
        using var response = await client.PostAsync("/api/admin/backups/run", null);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return (await response.Content.ReadFromJsonAsync<BackupsDto>())!.Runs[0].Id;
    }

    private static Task<string> StateOfAsync(NpgsqlConnection db, Guid runId) =>
        db.QuerySingleAsync<string>("SELECT state FROM backup_run WHERE id = @runId", new { runId });

    private static Task<long> CountAsync(NpgsqlConnection db) => db.QuerySingleAsync<long>("SELECT count(*) FROM backup_run");

    // Waits for the worker to have dealt with a row that was left Running.
    private static Task ClosedAsync(NpgsqlConnection db, Guid runId) =>
        Eventually.TrueAsync(async () => await StateOfAsync(db, runId) != "Running");

    private static async Task<Guid> FirstAsync(NpgsqlConnection db, string sql)
    {
        Guid? found = null;
        await Eventually.TrueAsync(async () =>
        {
            found = await db.QueryFirstOrDefaultAsync<Guid?>(sql);
            return found is not null;
        });
        return found.GetValueOrDefault();
    }

    // A blob folder and a key folder of their own, as a server's two volumes are.
    private CodexHostOptions NewServer() => new() { BlobRoot = NewFolder(), KeyFolder = NewFolder() };

    private string NewFolder()
    {
        var folder = BackupTestRuns.NewFolder();
        _folders.Add(folder);
        return folder;
    }
}
