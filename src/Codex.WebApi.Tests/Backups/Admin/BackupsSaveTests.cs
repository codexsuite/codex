using System.Net;
using System.Net.Http.Json;
using System.Text;
using Codex.Application.Features.Print.Render;
using Codex.Contracts.Backups;
using Codex.Contracts.Errors;
using Codex.TestSupport.Fixtures;
using Codex.TestSupport.Hosting;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Admin;

// PUT /api/admin/backups: what is saved, and the sentence of each refusal.
[TestFixture]
public class BackupsSaveTests : ApiFixture
{
    private const string NoDestination = "Choose where backups go: an S3 bucket or a folder.";
    private const string EveryMember = "Send enabled, cron and keep with every save.";
    private const string SetPassphrase = "Set a passphrase: every backup is encrypted with it.";
    private const string NoSecretKey = "Enter the secret key that goes with this access key ID.";

    private static readonly BackupDestinationRequest Folder =
        new("folder", null, new BackupFolderRequest("/mnt/made-up-share/"));

    // Nothing runs beside the test: its queued runs stay queued.
    protected override CodexHostOptions HostOptions => new() { Role = CodexRole.Web };

    private BackupAdminHost _backups = null!;

    [SetUp]
    public async Task StartBackupsHostAsync() => _backups = await BackupAdminHost.StartAsync(ConnectionString);

    [TearDown]
    public async Task DisposeBackupsHostAsync() => await _backups.DisposeAsync();

    [Test]
    public async Task Save_WhenValid_ShouldKeepTheNormalisedValuesAndAnswerThePage()
    {
        var destination = new BackupDestinationRequest(
            "s3", new BackupS3Request("eu-west-1", " ", " example-backups ", "codex", null, "AKIAEXAMPLE", BackupAdminHost.SecretKey), null);

        var response = await PutAsync(new SaveBackupsRequest(true, destination, " 0 2 * * * ", 14, BackupAdminHost.Passphrase));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = (await response.Content.ReadFromJsonAsync<BackupsDto>())!;
        page.State.ShouldBe("never_run");
        page.Settings.ShouldBe(new BackupSettingsDto(
            true,
            new BackupDestinationDto(
                "s3", new BackupS3Dto("eu-west-1", null, "example-backups", "codex/", false, "AKIAEXAMPLE", true), null),
            14, 1, "1 Jan", "1 Jan"));
        page.Schedule.Cron.ShouldBe("0 2 * * *");
    }

    [Test]
    public async Task Save_WhenTheDestinationIsBad_ShouldSaveNothing()
    {
        var destination = new BackupDestinationRequest(
            "s3", new BackupS3Request("eu-west-1", null, "", "codex/", false, null, null), null);

        var refusal = await RefusalAsync(new SaveBackupsRequest(true, destination, "0 2 * * *", 14, BackupAdminHost.Passphrase));

        refusal.ShouldBe("Enter the bucket name.");

        (await _backups.Settings.ReadAsync(CancellationToken.None)).ShouldBeNull();
    }

    [Test]
    public async Task Save_WhenTheSecretIsLeftOut_ShouldKeepIt()
    {
        await _backups.SaveAsync(destination: BackupAdminHost.S3());

        var response = await PutAsync(new SaveBackupsRequest(false, S3(secretKey: null), "0 3 * * *", 7, null));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = (await _backups.Settings.ReadAsync(CancellationToken.None))!;
        saved.Cron.ShouldBe("0 3 * * *");
        saved.Destination.S3!.SecretKey.ShouldBe(BackupAdminHost.SecretKey);
        saved.Passphrase.ShouldBe(BackupAdminHost.Passphrase);
        saved.PassphraseGeneration.ShouldBe(1);
    }

    // An empty body and an empty object.
    [TestCase("")]
    [TestCase("{}")]
    [TestCase("""{"destination":null}""")]
    [TestCase("""{"destination":{"provider":"tape"}}""")]
    [TestCase("""{"destination":{"provider":"s3","s3":null}}""")]
    [TestCase("""{"destination":{"provider":"folder","folder":null}}""")]
    public async Task Save_WhenNoDestinationIsChosen_ShouldBeRefused(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await _backups.Client.PutAsync("/api/admin/backups", content);

        (await response.ReadApiErrorAsync(HttpStatusCode.BadRequest)).ShouldBe(new ApiError(NoDestination, ApiErrorCodes.Validation));
    }

    [TestCase(null, "0 2 * * *", 14)]
    [TestCase(true, null, 14)]
    [TestCase(true, "0 2 * * *", null)]
    public async Task Save_WhenAMemberIsMissing_ShouldBeRefused(bool? enabled, string? cron, int? keep)
    {
        (await RefusalAsync(new SaveBackupsRequest(enabled, Folder, cron, keep, BackupAdminHost.Passphrase)))
            .ShouldBe(EveryMember);
    }

    [TestCase("often", 14, "a long enough passphrase", "Enter 5 fields: minute, hour, day of month, month and day of week.")]
    [TestCase("0 2 * * *", 0, "a long enough passphrase", "Keep between 1 and 365 backups.")]
    [TestCase("0 2 * * *", 14, "short", "The passphrase must be 12 to 256 characters.")]
    [TestCase("0 2 * * *", 14, null, SetPassphrase)]
    public async Task Save_WhenARuleRefuses_ShouldSayItsSentence(string cron, int keep, string? passphrase, string sentence)
    {
        (await RefusalAsync(new SaveBackupsRequest(true, Folder, cron, keep, passphrase))).ShouldBe(sentence);

        (await _backups.Settings.ReadAsync(CancellationToken.None)).ShouldBeNull();
    }

    // The keys are looked at before the schedule.
    [Test]
    public async Task Save_WhenAnAccessKeyHasNoSecretKey_ShouldBeRefused()
    {
        (await RefusalAsync(new SaveBackupsRequest(true, S3(secretKey: null), "often", 0, null))).ShouldBe(NoSecretKey);
    }

    [Test]
    public async Task Save_WhenLockedWithASecretKeyAndNoneSent_ShouldAskForItAgain()
    {
        await _backups.SaveAsync(destination: BackupAdminHost.S3());
        await using var other = BackupAdminHost.Another(ConnectionString, _backups.Clock);

        var refusal = await RefusalAsync(
            new SaveBackupsRequest(true, S3(secretKey: null), "0 2 * * *", 14, BackupAdminHost.Passphrase), other);

        refusal.ShouldBe("Type the secret key again: the saved one can't be read.");
    }

    [Test]
    public async Task Save_WhenLockedAndNoPassphraseIsSent_ShouldAskForOne()
    {
        await _backups.SaveAsync();
        await using var other = BackupAdminHost.Another(ConnectionString, _backups.Clock);

        (await RefusalAsync(new SaveBackupsRequest(true, Folder, "0 2 * * *", 14, null), other)).ShouldBe(SetPassphrase);
    }

    [Test]
    public async Task Save_WhenLockedAndAPassphraseIsSent_ShouldStartTheNextGeneration()
    {
        await _backups.SaveAsync();
        await using var other = BackupAdminHost.Another(ConnectionString, _backups.Clock);

        var response = await other.Client.PutAsJsonAsync(
            "/api/admin/backups", new SaveBackupsRequest(true, Folder, "0 2 * * *", 14, "another made-up passphrase"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = (await response.Content.ReadFromJsonAsync<BackupsDto>())!;
        page.State.ShouldBe("never_run");
        page.Settings!.PassphraseNumber.ShouldBe(2);
        page.Settings.Destination.Folder!.Path.ShouldBe("/mnt/made-up-share");
    }

    [Test]
    public async Task Save_WhenThereIsNoKeyFolder_ShouldBe503()
    {
        await using var without = BackupAdminHost.Another(
            ConnectionString, _backups.Clock, new CodexHostOptions { HasKeyFolder = false });

        var response = await without.Client.PutAsJsonAsync(
            "/api/admin/backups", new SaveBackupsRequest(true, Folder, "0 2 * * *", 14, BackupAdminHost.Passphrase));

        (await response.ReadApiErrorAsync(HttpStatusCode.ServiceUnavailable)).ShouldBe(new ApiError(
            "Backups need a key folder to keep the passphrase in. Set CODEX_DATA_PROTECTION_DIR to the same folder on the web app and the worker, then restart both.",
            ApiErrorCodes.NotConfigured));
    }

    // A folder below a file can't be created by anyone, root included.
    [Test]
    public async Task Save_WhenTheKeyFolderCannotBeWritten_ShouldBe503AndSaveNothing()
    {
        var file = Path.Combine("/tmp", $"codex-not-a-folder-{Guid.NewGuid():N}");
        await File.WriteAllTextAsync(file, string.Empty);
        try
        {
            using var logs = new LevelledLogs();
            await using var other = BackupAdminHost.Another(
                ConnectionString, _backups.Clock, new CodexHostOptions { KeyFolder = Path.Combine(file, "keys") }, logs.InstallIn);

            var response = await other.Client.PutAsJsonAsync(
                "/api/admin/backups", new SaveBackupsRequest(true, Folder, "0 2 * * *", 14, BackupAdminHost.Passphrase));

            (await response.ReadApiErrorAsync(HttpStatusCode.ServiceUnavailable)).ShouldBe(new ApiError(
                "Codex can't write to the key folder. Check that CODEX_DATA_PROTECTION_DIR is a folder the app can write to.",
                ApiErrorCodes.NotConfigured));
            (await other.Settings.ReadAsync(CancellationToken.None)).ShouldBeNull();
            logs.Lines.ShouldContain(l => l.Contains("CODEX_DATA_PROTECTION_DIR", StringComparison.Ordinal));
            logs.Lines.ShouldNotContain(l => l.Contains(BackupAdminHost.Passphrase, StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static BackupDestinationRequest S3(string? secretKey) => new(
        "s3", new BackupS3Request("eu-west-1", null, "example-backups", "codex/", false, "AKIAEXAMPLE", secretKey), null);

    private Task<HttpResponseMessage> PutAsync(SaveBackupsRequest request) =>
        _backups.Client.PutAsJsonAsync("/api/admin/backups", request);

    private async Task<string> RefusalAsync(SaveBackupsRequest request, BackupAdminHost? host = null)
    {
        var response = await (host ?? _backups).Client.PutAsJsonAsync("/api/admin/backups", request);

        var error = await response.ReadApiErrorAsync(HttpStatusCode.BadRequest);
        error.Code.ShouldBe(ApiErrorCodes.Validation);
        return error.Error;
    }
}
