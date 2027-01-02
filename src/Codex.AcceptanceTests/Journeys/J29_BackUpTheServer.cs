using System.Text.RegularExpressions;
using Codex.AcceptanceTests.Harness;
using Codex.AcceptanceTests.Pages.Auth;
using Codex.AcceptanceTests.Pages.Backups;

namespace Codex.AcceptanceTests.Journeys;

// J29 · Back up the server: JD, an admin, opens Backups from the account menu, chooses a folder, tests it, sets the
// schedule and a passphrase, saves, and presses Back up now. The same page, never reloaded, turns Healthy with a done
// run, and the folder holds the encrypted backup.
[TestFixture, Category("J29")]
public class J29_BackUpTheServer : JourneyTest
{
    private const string Passphrase = "a made-up passphrase for J29";
    private const string Schedule = "30 1 1 1 *";

    // Under /tmp: the pg_dump wrapper (PgTools) shares only that.
    private readonly string _folder = Path.Combine("/tmp", "codex-j29", Guid.NewGuid().ToString("N"));
    private IPage _admin = null!;
    private BackupsScreen _backups = null!;

    [OneTimeSetUp]
    public void CreateTheFolder() => Directory.CreateDirectory(_folder);

    [OneTimeTearDown]
    public void DeleteTheFolder() => Directory.Delete(_folder, recursive: true);

    [Test, Order(1)]
    public async Task Step1_WhenJdPicksBackupsInTheAccountMenu_ShouldSayNothingIsSetUp()
    {
        // One tab for all four steps, so the last one can tell it was never reloaded.
        _admin = await Page.Context.NewPageAsync();
        _backups = new BackupsScreen(_admin);
        await _admin.GotoAsync(Links.Library());
        await _admin.EvaluateAsync("() => { window.__sameLoad = true; }");

        var menu = new UserMenu(_admin);
        await menu.OpenAsync();
        await menu.Backups.ClickAsync();

        await Expect(_admin).ToHaveURLAsync(new Regex("/settings/backups$"));
        await Expect(_backups.Pill).ToHaveTextAsync("Not set up");
        await Expect(_backups.RunNow).ToBeDisabledAsync();
        await Expect(_backups.NoRuns).ToBeVisibleAsync();
    }

    [Test, Order(2)]
    public async Task Step2_WhenJdTestsAFolder_ShouldPass()
    {
        await _backups.ChooseFolderAsync(_folder);
        await _backups.TestAsync();

        await Expect(_backups.TestResult).ToHaveAttributeAsync("data-ok", "true");
        (await SavedSettingsAsync()).ShouldBe(0, "a test saves nothing");
    }

    [Test, Order(3)]
    public async Task Step3_WhenJdSavesAScheduleAndAPassphrase_ShouldSaySaved()
    {
        await Expect(_backups.Save).ToBeDisabledAsync();
        // Once a year, so no scheduled run joins the journey.
        await _backups.Cron.FillAsync(Schedule);
        await Expect(_backups.CronHint).ToContainTextAsync("01:30");
        await _backups.SetPassphraseAsync(Passphrase);

        await _backups.SaveAsync();

        await Expect(_backups.SaveDone).ToHaveTextAsync("Settings saved.");
        await Expect(_backups.SaveDone).ToBeFocusedAsync();
        // The form is filled again from the server's answer, so this is what was saved.
        await Expect(_backups.Cron).ToHaveValueAsync(Schedule);
        await Expect(_backups.Enabled).ToBeCheckedAsync();
        await Expect(_backups.Detail).ToContainTextAsync("01:30");
        await Expect(_backups.Save).ToBeDisabledAsync();
        await Expect(_backups.Passphrase).ToHaveValueAsync("");
        await Expect(_backups.Pill).ToHaveTextAsync("No backups yet");
        await Expect(_backups.RunNow).ToBeEnabledAsync();
        (await SavedSettingsAsync()).ShouldBe(1);
    }

    [Test, Order(4)]
    public async Task Step4_WhenJdPressesBackUpNow_ShouldTurnHealthyWithADoneRunWithoutAReload()
    {
        Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories).ShouldBeEmpty("nothing has run yet");

        await _backups.BackUpNowAsync();

        // The run dumps the database, through a container where the host has no pg_dump of its own.
        var patient = new LocatorAssertionsToHaveTextOptions { Timeout = 90_000 };
        await Expect(_backups.Pill).ToHaveTextAsync("Healthy", patient);
        await Expect(_backups.Runs.Filter(new() { HasText = "Done" })).ToHaveCountAsync(1);
        await Expect(_backups.Detail).ToContainTextAsync("Last backup");
        (await _admin.EvaluateAsync<bool>("() => window.__sameLoad === true")).ShouldBeTrue("the page was reloaded");

        var database = Directory.GetFiles(Path.Combine(_folder, "database"));
        database.Length.ShouldBe(1);
        Path.GetFileName(database[0]).ShouldEndWith(".slbk");
        var bytes = await File.ReadAllBytesAsync(database[0]);
        bytes.AsSpan().StartsWith("SLBK"u8).ShouldBeTrue("the object is not in the encrypted format");
        // A tar of the dump and the key ring would name its entries, and a dump starts with PGDMP.
        bytes.AsSpan().IndexOf("PGDMP"u8).ShouldBe(-1);
    }

    private Task<long> SavedSettingsAsync() => ScalarSqlAsync<long>("SELECT count(*) FROM backup_settings");
}
