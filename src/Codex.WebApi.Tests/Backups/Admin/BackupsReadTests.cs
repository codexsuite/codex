using System.Net.Http.Json;
using System.Text.Json;
using Codex.Application.Features.Print.Render;
using Codex.Contracts;
using Codex.Contracts.Backups;
using Codex.Core;
using Codex.TestSupport;
using Codex.TestSupport.Fixtures;
using Codex.TestSupport.Hosting;
using Dapper;
using Microsoft.Extensions.Time.Testing;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Admin;

// GET /api/admin/backups: each state in its exact words, and the rows of the history.
[TestFixture]
public class BackupsReadTests : ApiFixture
{
    private static readonly TimeSpan SevenHours = TimeSpan.FromHours(7);
    private static readonly string Jd = SeedIds.Users.Jd.ToString();

    // Nothing runs beside the test: its queued runs stay queued.
    protected override CodexHostOptions HostOptions => new() { Role = CodexRole.Web };

    private BackupAdminHost _backups = null!;
    private string _name = null!;

    [SetUp]
    public async Task StartBackupsHostAsync()
    {
        _backups = await BackupAdminHost.StartAsync(ConnectionString);
        await using var connection = await OpenDatabaseAsync();
        _name = (await connection.ExecuteScalarAsync<string>(
            "SELECT display_name FROM app_user WHERE id = @id", new { id = SeedIds.Users.Jd })).ShouldNotBeNull();
    }

    [TearDown]
    public async Task DisposeBackupsHostAsync() => await _backups.DisposeAsync();

    [Test]
    public async Task Read_WhenThereIsNoKeyFolder_ShouldSayOneIsNeeded()
    {
        await using var without = BackupAdminHost.Another(
            ConnectionString, new FakeTimeProvider(BackupAdminHost.Start), new CodexHostOptions { HasKeyFolder = false });

        var page = await without.ReadAsync();

        page.State.ShouldBe("needs_key_folder");
        page.Detail.ShouldBe(
            "Backups need a key folder to keep the passphrase in. Set CODEX_DATA_PROTECTION_DIR to the same folder on the web app and the worker, then restart both.");
        page.CanSave.ShouldBeFalse();
        page.CanRun.ShouldBeFalse();
    }

    [Test]
    public async Task Read_WhenNothingIsSaved_ShouldSayNotSetUpAndOfferTheDefaults()
    {
        var page = await _backups.ReadAsync();

        page.State.ShouldBe("not_set_up");
        page.Detail.ShouldBe("Nothing is backed up yet. Choose a destination and a passphrase, then save.");
        page.CanSave.ShouldBeTrue();
        page.CanRun.ShouldBeFalse();
        page.Settings.ShouldBeNull();
        page.Schedule.Cron.ShouldBe("0 2 * * *");
        page.Schedule.Text.ShouldBe("At 02:00");
        page.Schedule.Next.ShouldBe(["2027-01-02 02:00 UTC", "2027-01-03 02:00 UTC", "2027-01-04 02:00 UTC"]);
        page.Regions.ShouldContain(new BackupRegionDto("eu-west-1", "Europe (Ireland)"));
        page.Regions.Select(r => r.Name).ShouldBe(page.Regions.Select(r => r.Name).Order(StringComparer.Ordinal));
        page.Runs.ShouldBeEmpty();
    }

    [TestCase(
        "AKIAEXAMPLE",
        "Codex can't read the saved passphrase with this server's key folder. Type the passphrase and the secret key again and save. No backup runs until then.")]
    [TestCase(
        null,
        "Codex can't read the saved passphrase with this server's key folder. Type it again and save. No backup runs until then.")]
    public async Task Read_WhenTheKeyFolderIsAnother_ShouldSayLocked(string? accessKeyId, string detail)
    {
        await _backups.SaveAsync(destination: BackupAdminHost.S3(accessKeyId));
        await using var other = BackupAdminHost.Another(ConnectionString, _backups.Clock);

        var page = await other.ReadAsync();

        page.State.ShouldBe("locked");
        page.Detail.ShouldBe(detail);
        page.CanSave.ShouldBeTrue();
        page.CanRun.ShouldBeFalse();
        page.Settings!.Destination.S3!.HasSecretKey.ShouldBe(accessKeyId is not null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Read_WhenARunIsQueued_ShouldSayWhoAsked(bool named)
    {
        await _backups.SaveAsync();
        await _backups.QueuedAsync(TimeSpan.FromMinutes(5), named ? Jd : null);

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("queued");
        page.Detail.ShouldBe($"Asked for 5m ago{(named ? $" by {_name}" : "")}. The worker starts it within a few seconds.");
        page.CanRun.ShouldBeFalse();
        page.Runs.ShouldHaveSingleItem().Result.ShouldBe("queued");
    }

    [Test]
    public async Task Read_WhenAQueuedRunIsNotPickedUp_ShouldSayWaiting()
    {
        await _backups.SaveAsync();
        await _backups.QueuedAsync(TimeSpan.FromMinutes(6), Jd);

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("waiting");
        page.Detail.ShouldBe("Nothing has picked up the backup asked for 6m ago. Check that the Codex worker is running.");
        page.CanRun.ShouldBeFalse();
    }

    // The request waited while a scheduled run, which started later, finished.
    [Test]
    public async Task Read_WhenAnOlderRequestIsStillQueued_ShouldNotOfferAnother()
    {
        await _backups.SaveAsync();
        await _backups.QueuedAsync(TimeSpan.FromMinutes(2), Jd);
        await _backups.SucceededAsync(TimeSpan.FromMinutes(1));

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("ok");
        page.CanRun.ShouldBeFalse();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Read_WhenARunHoldsTheLock_ShouldSayRunning(bool named)
    {
        await _backups.SaveAsync();
        await _backups.RunningAsync(TimeSpan.FromMinutes(2), named ? Jd : null);
        await using var lease = await _backups.HoldLockAsync();

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("running");
        page.Detail.ShouldBe(named ? $"Started 2m ago by {_name}." : "Started 2m ago.");
        page.CanRun.ShouldBeFalse();
        var run = page.Runs.ShouldHaveSingleItem();
        run.Result.ShouldBe("running");
        run.Took.ShouldBeNull();
        run.Size.ShouldBeNull();
        run.Message.ShouldBeNull();
    }

    // The schedule is off in the second case: failing still wins.
    [TestCase(true)]
    [TestCase(false)]
    public async Task Read_WhenTheLastRunFailed_ShouldSayWhyAndWhenItLastSucceeded(bool enabled)
    {
        await _backups.SaveAsync(enabled);
        await _backups.SucceededAsync(SevenHours);
        await _backups.FailedAsync(TimeSpan.FromHours(1), "The destination refused the upload.");

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("failing");
        page.Detail.ShouldBe("The destination refused the upload. Last success 7h ago.");
        page.CanRun.ShouldBeTrue();
    }

    [Test]
    public async Task Read_WhenNoRunEverSucceeded_ShouldLeaveTheLastSuccessOut()
    {
        await _backups.SaveAsync();
        await _backups.FailedAsync(TimeSpan.FromHours(1), "The destination refused the upload.");

        var page = await _backups.ReadAsync();

        page.Detail.ShouldBe("The destination refused the upload.");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Read_WhenARunningRowsLockIsFree_ShouldSayItStopped(bool succeededBefore)
    {
        await _backups.SaveAsync();
        if (succeededBefore)
        {
            await _backups.SucceededAsync(SevenHours);
        }

        await _backups.RunningAsync(TimeSpan.FromHours(1), Jd);

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("failing");
        page.Detail.ShouldBe("The backup stopped before it finished." + (succeededBefore ? " Last success 7h ago." : ""));
        page.CanRun.ShouldBeFalse();
        page.Runs[0].Result.ShouldBe("failed");
        page.Runs[0].Message.ShouldBe("The backup stopped before it finished.");
    }

    // The run finishes between the read of its row and the look at the lock.
    [Test]
    public async Task Read_WhenARunFinishesAsTheLockIsChecked_ShouldSayOk()
    {
        var finishing = new FinishingLock();
        await using var backups = await BackupAdminHost.StartAsync(ConnectionString, services: finishing.InstallIn);
        await backups.SaveAsync();
        finishing.Run = (await backups.RunningAsync(TimeSpan.FromMinutes(2)), backups.Clock.GetUtcNow());

        var page = await backups.ReadAsync();

        finishing.Finished.ShouldBeTrue();
        page.State.ShouldBe("ok");
        page.Runs.ShouldHaveSingleItem().Result.ShouldBe("done");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Read_WhenAScheduledTimePassed_ShouldSayOverdue(bool succeededBefore)
    {
        await _backups.SaveAsync();
        if (succeededBefore)
        {
            await _backups.SucceededAsync(TimeSpan.Zero);
        }

        _backups.Clock.Advance(TimeSpan.FromHours(48));

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("overdue");
        var expected = "A scheduled backup did not run. Check that the Codex worker is running.";
        if (succeededBefore)
        {
            expected += $" Last success {DisplayDate.Relative(BackupAdminHost.Start, _backups.Clock)}.";
        }

        page.Detail.ShouldBe(expected);
        page.CanRun.ShouldBeTrue();
    }

    [TestCase(true, "First backup 2027-01-02 02:00 UTC, or back up now.")]
    [TestCase(false, "The schedule is off. Nothing is backed up until you press Back up now.")]
    public async Task Read_WhenNothingHasRun_ShouldSayNeverRun(bool enabled, string detail)
    {
        await _backups.SaveAsync(enabled);

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("never_run");
        page.Detail.ShouldBe(detail);
        page.CanRun.ShouldBeTrue();
    }

    [TestCase(true, 0, "Last backup 7h ago. Next one 2027-01-02 02:00 UTC.")]
    [TestCase(false, 0, "Last backup 7h ago. The schedule is off.")]
    [TestCase(true, 1, "Last backup 7h ago, with 1 file missing. Next one 2027-01-02 02:00 UTC.")]
    [TestCase(false, 3, "Last backup 7h ago, with 3 files missing. The schedule is off.")]
    public async Task Read_WhenTheLastRunSucceeded_ShouldSayOk(bool enabled, int missing, string detail)
    {
        await _backups.SaveAsync(enabled);
        await _backups.SucceededAsync(SevenHours, outcome: new BackupOutcome(2, 10, missing));

        var page = await _backups.ReadAsync();

        page.State.ShouldBe("ok");
        page.Detail.ShouldBe(detail);
        page.CanRun.ShouldBeTrue();
    }

    [Test]
    public async Task Read_WhenRunsFinished_ShouldWordTheirRows()
    {
        await _backups.SaveAsync();
        await _backups.SucceededAsync(
            TimeSpan.FromDays(15), TimeSpan.FromMinutes(65), 1_200_000_000, new BackupOutcome(340, 0, 0));
        await _backups.SucceededAsync(TimeSpan.FromDays(1), TimeSpan.FromSeconds(14), 47_000_000, new BackupOutcome(0, 500_000, 1));
        await _backups.SucceededAsync(SevenHours, databaseBytes: 999_999, outcome: new BackupOutcome(12, 0, 0));
        // The admin who asked for this one is gone.
        await _backups.FailedAsync(TimeSpan.FromHours(1), "The destination refused the upload.", requestedBy: Guid.NewGuid().ToString());
        await using (var connection = await OpenDatabaseAsync())
        {
            await connection.ExecuteAsync("UPDATE backup_run SET pruned_at = started_at WHERE files_copied = 340");
        }

        var runs = (await _backups.ReadAsync()).Runs;

        runs.Select(r => r.Result).ShouldBe(["failed", "done", "done", "done"]);
        runs.Select(r => r.Took).ShouldBe(["3 min", "12 s", "14 s", "1 h 5 min"]);
        runs.Select(r => r.Size).ShouldBe([null, "1 MB", "47.5 MB", "1.2 GB"]);
        runs.Select(r => r.Files).ShouldBe([null, "12 new", "0 new, 1 missing", "340 new"]);
        runs.Select(r => r.Deleted).ShouldBe([false, false, false, true]);
        runs.Select(r => r.Scheduled).ShouldBe([false, true, true, true]);
        runs.Select(r => r.StartedLabel).ShouldBe(["1h ago", "7h ago", "Yesterday", "17 Dec 2026"]);
        runs[0].By.ShouldBeNull();
        runs[0].Message.ShouldBe("The destination refused the upload.");
        runs[0].PassphraseNumber.ShouldBe(1);
    }

    [Test]
    public async Task Read_WhenSaved_ShouldNeverHoldASecret()
    {
        await _backups.SaveAsync(destination: BackupAdminHost.S3());

        var body = await _backups.Client.GetStringAsync("/api/admin/backups");

        body.ShouldContain("example-backups");
        body.ShouldContain("\"hasSecretKey\":true");
        body.ShouldNotContain(BackupAdminHost.SecretKey);
        body.ShouldNotContain(BackupAdminHost.Passphrase);
    }

    [Test]
    public async Task Read_WhenAnswered_ShouldMatchTheSample()
    {
        await _backups.SaveAsync(destination: BackupAdminHost.S3());
        await _backups.SucceededAsync(SevenHours);
        await _backups.FailedAsync(TimeSpan.FromHours(1), "The destination refused the upload.");
        await _backups.QueuedAsync(TimeSpan.Zero, Jd);

        var actual = await _backups.Client.GetFromJsonAsync<JsonElement>("/api/admin/backups");

        using var sample = JsonDocument.Parse(await File.ReadAllTextAsync(
            Path.Combine(RepoPaths.WebApiProject, "..", "Codex.TestSupport", "Fixtures", "backups.json")));
        Shape(actual, "$").ShouldBe(Shape(sample.RootElement, "$"), ignoreOrder: true);
    }

    [TestCase("0 2 * * *", null, "At 02:00", 3)]
    [TestCase("0 2 * *", "Enter 5 fields: minute, hour, day of month, month and day of week.", null, 0)]
    [TestCase("*/5 * * * *", "Runs must be at least 1 hour apart.", null, 0)]
    [TestCase(null, "Enter 5 fields: minute, hour, day of month, month and day of week.", null, 0)]
    public async Task Schedule_WhenAsked_ShouldPreviewOrSayWhatIsWrong(string? cron, string? error, string? text, int next)
    {
        var response = await _backups.Client.PostAsJsonAsync("/api/admin/backups/schedule", new BackupScheduleRequest(cron));

        var schedule = (await response.Content.ReadFromJsonAsync<BackupScheduleDto>())!;
        schedule.Cron.ShouldBe(cron ?? "");
        schedule.Error.ShouldBe(error);
        schedule.Text.ShouldBe(text);
        schedule.Next.Count.ShouldBe(next);
    }

    // Every member with the kinds of value it takes, over all the elements of an array.
    private static HashSet<string> Shape(JsonElement element, string path)
    {
        var kind = element.ValueKind is JsonValueKind.False ? JsonValueKind.True : element.ValueKind;
        var shape = new HashSet<string> { $"{path}: {kind}" };
        if (element.ValueKind == JsonValueKind.Object)
        {
            shape.UnionWith(element.EnumerateObject().SelectMany(p => Shape(p.Value, $"{path}.{p.Name}")));
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            shape.UnionWith(element.EnumerateArray().SelectMany(e => Shape(e, $"{path}[]")));
        }

        return shape;
    }
}
