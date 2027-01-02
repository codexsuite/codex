using System.Net;
using System.Net.Http.Json;
using Codex.Application.Features.Backups.Admin;
using Codex.Application.Features.Print.Render;
using Codex.Contracts.Backups;
using Codex.Contracts.Errors;
using Codex.TestSupport.Fixtures;
using Codex.TestSupport.Hosting;
using Microsoft.Extensions.DependencyInjection;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Admin;

// POST /api/admin/backups/test: the destination is tried at once, and a failure is an answer, not an error.
[TestFixture]
public class BackupsTestConnectionTests : ApiFixture
{
    // Nothing runs beside the test: its queued runs stay queued.
    protected override CodexHostOptions HostOptions => new() { Role = CodexRole.Web };

    [Test]
    public async Task Test_WhenTheFolderIsThere_ShouldBeOk()
    {
        var folder = BackupTestRuns.NewFolder();
        try
        {
            var result = await TestAsync(Client, Folder(folder));

            result.Ok.ShouldBeTrue();
            result.Message.ShouldContain(folder);
            Directory.GetFileSystemEntries(folder).ShouldBeEmpty();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task Test_WhenTheFolderIsMissing_ShouldNotBeOk()
    {
        var result = await TestAsync(Client, Folder($"/tmp/codex-missing-{Guid.NewGuid():N}"));

        result.Ok.ShouldBeFalse();
        result.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Test]
    public async Task Test_WhenTheS3PortIsClosed_ShouldNotBeOk()
    {
        var s3 = new BackupS3Request(
            "us-east-1", "http://127.0.0.1:1", "example-backups", "codex/", true, "AKIAEXAMPLE", BackupAdminHost.SecretKey);

        var result = await TestAsync(Client, new BackupDestinationRequest("s3", s3, null));

        result.Ok.ShouldBeFalse();
        result.Message.ShouldContain("example-backups");
        result.Message.ShouldNotContain(BackupAdminHost.SecretKey);
    }

    [Test]
    public async Task Test_WhenTheSecretKeyIsLeftOut_ShouldUseTheSavedOne()
    {
        var destinations = new FakeDestinations();
        await using var backups = await StartWithAsync(destinations);
        await backups.SaveAsync(destination: BackupAdminHost.S3());

        var result = await TestAsync(backups.Client, S3(secretKey: null));

        result.ShouldBe(new BackupTestDto(true, "The probe's own words."));
        destinations.Created.ShouldNotBeNull().S3!.SecretKey.ShouldBe(BackupAdminHost.SecretKey);
        destinations.Disposed.ShouldBeTrue();
    }

    [Test]
    public async Task Test_WhenTheDestinationDoesNotAnswer_ShouldGiveUpAfter30Seconds()
    {
        var destinations = new FakeDestinations { Hangs = true };
        await using var backups = await StartWithAsync(destinations);

        var answer = TestAsync(backups.Client, Folder("/mnt/made-up-share"));
        await destinations.Probed.Task;
        answer.IsCompleted.ShouldBeFalse();
        backups.Clock.Advance(TimeSpan.FromSeconds(30));

        (await answer).ShouldBe(new BackupTestDto(false, "The destination did not answer within 30 seconds."));
    }

    [Test]
    public async Task Test_WhenTheLimitPasses_ShouldDisposeAfterTheProbeCleanedUp()
    {
        var destinations = new FakeDestinations { CleansUp = true };
        await using var backups = await StartWithAsync(destinations);

        var answer = TestAsync(backups.Client, Folder("/mnt/made-up-share"));
        await destinations.Probed.Task;
        backups.Clock.Advance(TimeSpan.FromSeconds(30));

        (await answer).Ok.ShouldBeFalse();
        await ShouldDisposeAfterCleaningUpAsync(destinations);
    }

    // The service itself: the test sees when it has returned.
    [Test]
    public async Task Test_WhenTheRequestIsCancelled_ShouldDisposeAfterTheProbeCleanedUp()
    {
        var destinations = new FakeDestinations { CleansUp = true };
        await using var backups = await StartWithAsync(destinations);
        await using var scope = backups.Host.Services.CreateAsyncScope();
        var test = scope.ServiceProvider.GetRequiredService<BackupConnectionTest>();
        using var request = new CancellationTokenSource();

        var answer = test.TestAsync(Folder("/mnt/made-up-share"), request.Token);
        await destinations.Probed.Task;
        await request.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(answer);
        await ShouldDisposeAfterCleaningUpAsync(destinations);
    }

    [Test]
    public async Task Test_WhenItFailsUnexpectedly_ShouldNameNoSecret()
    {
        using var logs = new LevelledLogs();
        var destinations = new FakeDestinations { Failure = new InvalidOperationException($"boom {BackupAdminHost.SecretKey}") };
        await using var backups = await StartWithAsync(destinations, logs);

        var result = await TestAsync(backups.Client, S3(BackupAdminHost.SecretKey));

        result.ShouldBe(new BackupTestDto(false, "The test failed. Check the destination and try again."));
        logs.Lines.ShouldContain(l => l.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        logs.Lines.ShouldNotContain(l => l.Contains(BackupAdminHost.SecretKey, StringComparison.Ordinal));
    }

    [Test]
    public async Task Test_WhenTheRequestIsRefused_ShouldSayWhy()
    {
        await using var backups = await BackupAdminHost.StartAsync(ConnectionString);

        var noBody = await RefusalAsync(backups.Client, null);
        var noBlock = await RefusalAsync(backups.Client, new BackupDestinationRequest("s3", null, null));
        var noPath = await RefusalAsync(backups.Client, Folder(""));
        var noSecret = await RefusalAsync(backups.Client, S3(secretKey: null));
        await backups.SaveAsync(destination: BackupAdminHost.S3());
        await using var other = BackupAdminHost.Another(ConnectionString, backups.Clock);
        var unreadable = await RefusalAsync(other.Client, S3(secretKey: null));

        new[] { noBody, noBlock, noPath, noSecret, unreadable }.ShouldBe(
        [
            "Choose where backups go: an S3 bucket or a folder.",
            "Choose where backups go: an S3 bucket or a folder.",
            "Enter the folder path.",
            "Enter the secret key that goes with this access key ID.",
            "Type the secret key again: the saved one can't be read.",
        ]);
    }

    // The answer has been given and the probe is still removing its test object.
    private static async Task ShouldDisposeAfterCleaningUpAsync(FakeDestinations destinations)
    {
        await ShouldHappenAsync(destinations.Cancelled.Task);
        destinations.Disposed.ShouldBeFalse();

        destinations.CleanUp.SetResult();

        await ShouldHappenAsync(destinations.Gone.Task);
        destinations.Steps.ShouldBe("cleaned up, disposed");
    }

    private static async Task ShouldHappenAsync(Task expected) =>
        (await Task.WhenAny(expected, Task.Delay(TimeSpan.FromSeconds(10)))).ShouldBe(expected);

    private Task<BackupAdminHost> StartWithAsync(FakeDestinations destinations, LevelledLogs? logs = null) =>
        BackupAdminHost.StartAsync(ConnectionString, services: services =>
        {
            services.AddSingleton<IBackupDestinationFactory>(destinations);
            logs?.InstallIn(services);
        });

    private static BackupDestinationRequest Folder(string path) => new("folder", null, new BackupFolderRequest(path));

    private static BackupDestinationRequest S3(string? secretKey) => new(
        "s3", new BackupS3Request("eu-west-1", null, "example-backups", "codex/", false, "AKIAEXAMPLE", secretKey), null);

    private static async Task<BackupTestDto> TestAsync(HttpClient client, BackupDestinationRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/admin/backups/test", request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<BackupTestDto>())!;
    }

    private static async Task<string> RefusalAsync(HttpClient client, BackupDestinationRequest? request)
    {
        var response = await client.PostAsJsonAsync("/api/admin/backups/test", request);

        var error = await response.ReadApiErrorAsync(HttpStatusCode.BadRequest);
        error.Code.ShouldBe(ApiErrorCodes.Validation);
        return error.Error;
    }
}
