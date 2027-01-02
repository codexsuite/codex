using System.Net;
using Codex.Application.Features.Ai.Integrations;
using Codex.Application.Features.Backups;
using Codex.Application.Features.Print.Render;
using Codex.Contracts.Backups;
using Codex.TestSupport.Fixtures;
using Codex.TestSupport.Hosting;
using Dapper;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups;

// The saved settings: what is kept, what is protected, and what a server with another key folder, or none, sees.
[TestFixture]
public class BackupSettingsTests : ApiFixture
{
    private const string FirstPassphrase = "first made-up passphrase";
    private const string SecondPassphrase = "second made-up passphrase";
    private const string SecretKey = "made-up-secret-key";

    // Nothing runs, so no hosted service reads the settings beside the test.
    protected override CodexHostOptions HostOptions => new() { Role = CodexRole.Web };

    private IBackupSettings Settings => Host.Services.GetRequiredService<IBackupSettings>();

    [Test, Order(1)]
    public async Task Save_WhenTwoFirstSavesMeet_ShouldKeepOneRowAndCountBoth()
    {
        (await Settings.ReadAsync(CancellationToken.None)).ShouldBeNull();

        await Task.WhenAll(SaveAsync(S3(SecretKey), FirstPassphrase), SaveAsync(S3(SecretKey), SecondPassphrase));

        (await Settings.ReadAsync(CancellationToken.None))!.PassphraseGeneration.ShouldBe(2);
        await using var connection = await OpenDatabaseAsync();
        (await connection.ExecuteScalarAsync<int>("SELECT count(*)::int FROM backup_settings")).ShouldBe(1);
    }

    [Test, Order(2)]
    public async Task Save_WhenThePassphraseIsNew_ShouldStartTheNextGeneration()
    {
        var before = (await Settings.ReadAsync(CancellationToken.None))!;

        await SaveAsync(S3(SecretKey), FirstPassphrase);
        var changed = (await Settings.ReadAsync(CancellationToken.None))!;
        await SaveAsync(S3(SecretKey), null);
        var kept = (await Settings.ReadAsync(CancellationToken.None))!;

        changed.PassphraseGeneration.ShouldBe(before.PassphraseGeneration + 1);
        changed.PassphraseSetAt.ShouldBeGreaterThan(before.PassphraseSetAt);
        kept.Passphrase.ShouldBe(FirstPassphrase);
        kept.PassphraseGeneration.ShouldBe(changed.PassphraseGeneration);
        kept.PassphraseSetAt.ShouldBe(changed.PassphraseSetAt);
        kept.UpdatedAt.ShouldBeGreaterThan(changed.UpdatedAt);
    }

    [Test, Order(3)]
    public async Task Save_WhenTheSecretKeyIsNull_ShouldKeepTheSavedOne()
    {
        await SaveAsync(S3(SecretKey), null);

        await SaveAsync(S3(null), null);
        var kept = (await Settings.ReadAsync(CancellationToken.None))!;
        await SaveAsync(S3(string.Empty), null);
        var cleared = (await Settings.ReadAsync(CancellationToken.None))!;
        await SaveAsync(S3(SecretKey), null);
        await SaveAsync(S3(SecretKey, accessKeyId: null), null);
        var withoutKeyId = (await Settings.ReadAsync(CancellationToken.None))!;

        kept.Destination.S3!.SecretKey.ShouldBe(SecretKey);
        kept.HasSecretKey.ShouldBeTrue();
        cleared.Destination.S3!.SecretKey.ShouldBeNull();
        cleared.HasSecretKey.ShouldBeFalse();
        cleared.SecretsReadable.ShouldBeTrue();
        withoutKeyId.HasSecretKey.ShouldBeFalse();
    }

    [Test, Order(4)]
    public async Task Save_WhenReadAsRows_ShouldHoldNoSecret()
    {
        await SaveAsync(S3(SecretKey), FirstPassphrase);

        await using var connection = await OpenDatabaseAsync();
        var row = await connection.ExecuteScalarAsync<string>("SELECT backup_settings::text FROM backup_settings");

        row.ShouldNotBeNull().ShouldContain("example-backups");
        row.ShouldNotContain(FirstPassphrase);
        row.ShouldNotContain(SecretKey);
    }

    [Test, Order(5)]
    public async Task Secrets_WhenOnlyTheDatabaseIsKnown_ShouldNotOpen()
    {
        // The cookie ring is in data_protection_key, so a dump holds it: this provider is all a dump gives.
        var cookieRing = Host.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository.ShouldNotBeNull();
        var fromDump = Host.Services.GetRequiredService<IDataProtectionProvider>();
        var cookie = fromDump.CreateProtector("Codex.Backups.Secret.v1");
        cookie.Unprotect(cookie.Protect("proof")).ShouldBe("proof");
        cookieRing.GetAllElements().ShouldNotBeEmpty();
        await using var connection = await OpenDatabaseAsync();
        var saved = await connection.ExecuteScalarAsync<string>("SELECT passphrase FROM backup_settings");

        Should.Throw<System.Security.Cryptography.CryptographicException>(() => cookie.Unprotect(saved!));
    }

    [Test, Order(6)]
    public async Task Read_WhenTheKeyFolderChanged_ShouldSaySecretsAreNotReadable()
    {
        var otherFolder = Directory.CreateTempSubdirectory("codex-other-keys-").FullName;
        await using var other = CodexHost.Start(
            ConnectionString, options: new CodexHostOptions { Role = CodexRole.Web, KeyFolder = otherFolder });

        var saved = (await other.Services.GetRequiredService<IBackupSettings>().ReadAsync(CancellationToken.None))!;

        saved.SecretsReadable.ShouldBeFalse();
        saved.Passphrase.ShouldBeNull();
        saved.Destination.S3!.SecretKey.ShouldBeNull();
        saved.HasSecretKey.ShouldBeTrue();
        await Should.ThrowAsync<InvalidOperationException>(
            () => other.Services.GetRequiredService<IBackupConfigReader>().ReadAsync(CancellationToken.None));
    }

    [Test, Order(7)]
    public async Task Read_WhenARowIsSavedAndThereIsNoKeyFolder_ShouldThrowAndLogTheSetting()
    {
        using var logs = new LevelledLogs();
        await using var other = CodexHost.Start(
            ConnectionString,
            logs.InstallIn,
            new CodexHostOptions { Role = CodexRole.Web, HasKeyFolder = false });
        var reader = other.Services.GetRequiredService<IBackupConfigReader>();

        var first = await Should.ThrowAsync<InvalidOperationException>(() => reader.ReadAsync(CancellationToken.None));
        await Should.ThrowAsync<InvalidOperationException>(() => reader.ReadAsync(CancellationToken.None));

        var ours = logs.Above(LogLevel.Warning).Where(l => l.StartsWith(typeof(BackupConfigReader).FullName!, StringComparison.Ordinal)).ToList();
        ours.Count.ShouldBe(1);
        ours[0].ShouldContain(AiSettings.DataProtectionDirKey);
        foreach (var text in logs.Lines.Append(first.Message))
        {
            text.ShouldNotContain(FirstPassphrase);
            text.ShouldNotContain(SecretKey);
        }
    }

    [Test, Order(8)]
    public async Task ToString_WhenARequestHoldsSecrets_ShouldPrintNone()
    {
        var s3 = new BackupS3Request("eu-west-1", "https://user:made-up-url-secret@host.invalid", "example-backups", "codex/", false, "AKIAEXAMPLE", SecretKey);
        var request = new SaveBackupsRequest(true, new BackupDestinationRequest("s3", s3, null), "0 2 * * *", 14, FirstPassphrase);
        var saved = (await Settings.ReadAsync(CancellationToken.None))!;
        saved.Passphrase.ShouldBe(FirstPassphrase);

        foreach (var text in new[] { request.ToString(), s3.ToString(), saved.ToString() })
        {
            text.ShouldContain("example-backups");
            text.ShouldNotContain(FirstPassphrase);
            text.ShouldNotContain(SecretKey);
            text.ShouldNotContain("made-up-url-secret");
        }
    }

    // A folder below a file can't be created by anyone, root included.
    [TestCase(CodexRole.Web), Order(9)]
    [TestCase(CodexRole.All)]
    public async Task Startup_WhenTheKeyFolderCannotBeCreated_ShouldStartAndLogTheSettingOnRead(string role)
    {
        var file = Path.Combine("/tmp", $"codex-not-a-folder-{Guid.NewGuid():N}");
        await File.WriteAllTextAsync(file, string.Empty);
        try
        {
            using var logs = new LevelledLogs();
            await using var other = CodexHost.Start(
                ConnectionString,
                logs.InstallIn,
                new CodexHostOptions { Role = role, KeyFolder = Path.Combine(file, "keys") });
            using var client = other.CreateClient();
            (await client.GetAsync("/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
            var reader = other.Services.GetRequiredService<IBackupConfigReader>();

            var first = await Should.ThrowAsync<InvalidOperationException>(() => reader.ReadAsync(CancellationToken.None));
            await Should.ThrowAsync<InvalidOperationException>(() => reader.ReadAsync(CancellationToken.None));

            var ours = logs.Above(LogLevel.Warning)
                .Where(l => l.StartsWith(typeof(BackupConfigReader).FullName!, StringComparison.Ordinal))
                .ToList();
            ours.ShouldHaveSingleItem().ShouldContain(AiSettings.DataProtectionDirKey);
            foreach (var text in logs.Lines.Append(first.Message))
            {
                text.ShouldNotContain(FirstPassphrase);
                text.ShouldNotContain(SecretKey);
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static BackupDestinationConfig S3(string? secretKey, string? accessKeyId = "AKIAEXAMPLE") =>
        new(
            BackupDestinationConfig.S3Provider,
            new S3DestinationConfig("eu-west-1", null, "example-backups", "codex/", false, accessKeyId, secretKey));

    private Task SaveAsync(BackupDestinationConfig destination, string? passphrase) =>
        Settings.SaveAsync(false, destination, "0 2 * * *", 14, passphrase, CancellationToken.None);
}
