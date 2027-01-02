using Codex.AcceptanceTests.Harness;
using Codex.AcceptanceTests.Pages.Auth;
using Codex.AcceptanceTests.Pages.Backups;
using Codex.AcceptanceTests.Pages.Shell;
using Codex.TestSupport.Hosting;

namespace Codex.AcceptanceTests.Journeys;

// J29, what goes wrong: a refused save keeps what was typed, a folder that isn't there fails its test, and someone who
// isn't an admin has no Backups item and is refused at the address. Nothing here saves anything.
[TestFixture, Category("J29")]
public class J29_BackUpTheServer_Negative : JourneyTest
{
    private static readonly Guid Writer = new("0199c0de-0000-7000-8000-0000000000c2");

    private static readonly string MissingFolder = Path.Combine("/tmp", "codex-j29", "not-there", Guid.NewGuid().ToString("N"));

    [Test]
    public async Task Save_WhenTheScheduleIsRefused_ShouldKeepWhatWasTyped()
    {
        const string passphrase = "a made-up passphrase for J29";
        var backups = new BackupsScreen(Page);
        await Page.GotoAsync("/settings/backups");
        await backups.ChooseFolderAsync(MissingFolder);
        await backups.Cron.FillAsync("every night");
        await backups.Keep.FillAsync("7");
        await backups.SetPassphraseAsync(passphrase);

        await backups.SaveAsync();

        await Expect(backups.SaveError).ToHaveTextAsync("Enter 5 fields: minute, hour, day of month, month and day of week.");
        await Expect(backups.SaveError).ToBeFocusedAsync();
        await Expect(backups.SaveDone).ToHaveTextAsync("");
        await Expect(backups.Folder).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(backups.FolderPath).ToHaveValueAsync(MissingFolder);
        await Expect(backups.Cron).ToHaveValueAsync("every night");
        await Expect(backups.Keep).ToHaveValueAsync("7");
        await Expect(backups.Passphrase).ToHaveValueAsync(passphrase);
        await Expect(backups.PassphraseAgain).ToHaveValueAsync(passphrase);
        (await ScalarSqlAsync<long>("SELECT count(*) FROM backup_settings")).ShouldBe(0);
    }

    [Test]
    public async Task Test_WhenTheFolderIsNotThere_ShouldFail()
    {
        var backups = new BackupsScreen(Page);
        await Page.GotoAsync("/settings/backups");
        await backups.ChooseFolderAsync(MissingFolder);

        await backups.TestAsync();

        await Expect(backups.TestResult).ToHaveAttributeAsync("data-ok", "false");
        await Expect(backups.TestResult).ToContainTextAsync("doesn't exist");
        Directory.Exists(MissingFolder).ShouldBeFalse("the test made the folder");
    }

    [Test]
    public async Task Backups_WhenNotAnAdmin_ShouldNotBeOfferedAndShouldRefuseTheAddress()
    {
        const string email = "writer@example.test";
        await TestUsers.CreateAsync(ConnectionString, email, "Wendy Writer", TestUsers.DevPassword, id: Writer);
        await using var context = await Page.Context.Browser!.NewContextAsync(new BrowserNewContextOptions { BaseURL = BaseUrl });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/login");
        await new LoginScreen(page).SignInAsync(email, TestUsers.DevPassword);

        var menu = new UserMenu(page);
        await menu.OpenAsync();
        await Expect(menu.Account).ToBeVisibleAsync();
        await Expect(menu.Backups).ToHaveCountAsync(0);

        await page.GotoAsync("/settings/backups");

        await Expect(page.GetByTestId(ShellTestIds.NotFound)).ToContainTextAsync("Only admins can manage backups");
        await Expect(new BackupsScreen(page).Root).ToHaveCountAsync(0);
    }
}
