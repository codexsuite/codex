using System.Formats.Tar;
using System.Diagnostics;
using System.Net;
using Codex.Application.Features.Backups;
using Codex.TestSupport.Database;
using Codex.TestSupport.Fixtures;
using Codex.TestSupport.Hosting;
using Codex.WebApi.Tests.AiIntegrations;
using Codex.WebApi.Worker;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShipLean.Backups;
using ShipLean.Backups.Cli;

namespace Codex.WebApi.Tests.Backups;

// The package in the real host: quiet until something is saved, then a run writes an archive that opens.
[TestFixture]
public class BackupWiringTests : ApiFixture
{
    private readonly LevelledLogs _logs = new();

    protected override Action<IServiceCollection>? ConfigureTestServices => _logs.InstallIn;

    [OneTimeTearDown]
    public void DisposeLogs() => _logs.Dispose();

    [Test, Order(1)]
    public async Task Services_WhenNothingIsSaved_ShouldStayQuiet()
    {
        var jobs = Host.Services.GetServices<IHostedService>().OfType<RoleGatedHostedService>()
            .Where(s => WorkerRoleServices.JobsOnly.Contains(s.Inner.GetType()))
            .ToList();
        jobs.Count.ShouldBe(3);
        jobs.ShouldAllBe(s => s.Runs);
        Host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ShipLean.Backups.Probe").LogWarning("seen");

        // Each service looks as it starts, and the queue is polled again every 2 seconds.
        await using var connection = await OpenDatabaseAsync();
        await BackupTestRuns.HoldsForAsync(TimeSpan.FromSeconds(3), async () =>
        {
            _logs.Above(LogLevel.Information).Where(l => l.Contains("Backup", StringComparison.Ordinal))
                .ShouldHaveSingleItem().ShouldEndWith("seen");
            (await connection.ExecuteScalarAsync<int>(
                "SELECT (SELECT count(*) FROM backup_run)::int + (SELECT count(*) FROM backup_settings)::int")).ShouldBe(0);
        });
    }

    [Test, Order(2)]
    public async Task Run_WhenSavedToAFolder_ShouldWriteAnArchiveThatOpens()
    {
        var destination = BackupTestRuns.NewFolder();
        var work = BackupTestRuns.NewFolder();
        try
        {
            var run = await BackupTestRuns.RunAsync(Host, destination);

            run.Error.ShouldBeNull();
            run.State.ShouldBe(BackupRunState.Succeeded);
            var archive = Path.Combine(work, "run.tar");
            var passphrase = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["CODEX_BACKUP_PASSPHRASE"] = BackupTestRuns.Passphrase })
                .Build();
            var errors = new StringWriter();
            var exit = await BackupCli.RunAsync(
                ["decrypt-backup", "--in", Path.Combine(destination, run.DatabaseObjectKey!), "--out", archive],
                TextReader.Null, TextWriter.Null, errors, passphrase,
                new BackupCliOptions(
                    CodexBackups.Options, _ => throw new NotSupportedException(), "CODEX_BLOB_ROOT", CodexBackups.FilesMode));
            exit.ShouldBe(0, errors.ToString());

            var extracted = Directory.CreateDirectory(Path.Combine(work, "extracted")).FullName;
            await TarFile.ExtractToDirectoryAsync(archive, extracted, overwriteFiles: false);
            Directory.GetFiles(Path.Combine(extracted, "folders", "codex-keys"), "key-*.xml").ShouldNotBeEmpty();
            var listing = await PgRestoreListAsync(Path.Combine(extracted, "database.dump"));
            listing.ShouldContain("TABLE DATA public backup_settings");
            listing.ShouldContain("TABLE DATA public book");
        }
        finally
        {
            Directory.Delete(destination, recursive: true);
            Directory.Delete(work, recursive: true);
        }
    }

    [Test, Order(3)]
    public async Task Startup_WhenNoKeyFolderIsSet_ShouldStillStart()
    {
        await using var database = await CodexDatabase.CloneSeedAsync();
        await using var host = CodexHost.Start(database.ConnectionString, options: new CodexHostOptions { HasKeyFolder = false });
        using var client = host.CreateClient();

        (await client.GetAsync("/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
        host.Services.GetRequiredService<IBackupSettings>().HasKeyFolder.ShouldBeFalse();
    }

    // A database that was never migrated (CODEX_DB_MIGRATE=false) has no backup tables.
    [Test, Order(4)]
    public async Task Startup_WhenTheTablesAreMissing_ShouldStillStart()
    {
        await using var database = await CodexDatabase.CloneSeedAsync();
        await using (var connection = await database.OpenAsync())
        {
            await connection.ExecuteAsync("DROP TABLE backup_run, backup_settings");
        }

        await using var host = CodexHost.Start(database.ConnectionString);
        using var client = host.CreateClient();

        (await client.GetAsync("/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test, Order(5)]
    public async Task RunAsync_WhenCalledTwice_ShouldKeepOnePassphraseGeneration()
    {
        var destination = BackupTestRuns.NewFolder();
        try
        {
            var first = await BackupTestRuns.RunAsync(Host, destination);
            var second = await BackupTestRuns.RunAsync(Host, destination);

            second.State.ShouldBe(BackupRunState.Succeeded);
            second.PassphraseGeneration.ShouldBe(first.PassphraseGeneration);
        }
        finally
        {
            Directory.Delete(destination, recursive: true);
        }
    }

    private static async Task<string> PgRestoreListAsync(string dump)
    {
        using var process = Process.Start(new ProcessStartInfo(PgTools.PgRestore, ["--list", dump])
        {
            RedirectStandardOutput = true,
        })!;
        var listing = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        process.ExitCode.ShouldBe(0);
        return listing;
    }
}
