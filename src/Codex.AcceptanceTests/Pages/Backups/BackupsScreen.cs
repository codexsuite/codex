using System.Text.RegularExpressions;

namespace Codex.AcceptanceTests.Pages.Backups;

// /settings/backups.
public sealed class BackupsScreen(IPage page)
{
    public ILocator Root => page.GetByTestId(BackupsTestIds.Page);

    public ILocator Pill => page.GetByTestId(BackupsTestIds.Pill);

    public ILocator Detail => page.GetByTestId(BackupsTestIds.Detail);

    public ILocator RunNow => page.GetByTestId(BackupsTestIds.RunNow);

    public ILocator RunError => page.GetByTestId(BackupsTestIds.RunError);

    public ILocator Folder => page.GetByTestId(BackupsTestIds.Provider("folder"));

    public ILocator Enabled => page.GetByTestId(BackupsTestIds.Enabled);

    public ILocator Cron => page.GetByTestId(BackupsTestIds.Cron);

    public ILocator CronHint => page.GetByTestId(BackupsTestIds.CronHint);

    public ILocator Keep => page.GetByTestId(BackupsTestIds.Keep);

    public ILocator Passphrase => page.GetByTestId(BackupsTestIds.Passphrase);

    public ILocator PassphraseAgain => page.GetByTestId(BackupsTestIds.PassphraseAgain);

    public ILocator FolderPath => page.GetByTestId(BackupsTestIds.FolderPath);

    public ILocator TestResult => page.GetByTestId(BackupsTestIds.TestResult);

    public ILocator Save => page.GetByTestId(BackupsTestIds.Save);

    // The line that says a save went through. It is there, empty, before one, and takes the focus after it.
    public ILocator SaveDone => page.GetByTestId(BackupsTestIds.SaveDone);

    public ILocator SaveError => page.GetByTestId(BackupsTestIds.SaveError);

    public ILocator Saved => page.GetByTestId(BackupsTestIds.Saved);

    public ILocator NoRuns => page.GetByTestId(BackupsTestIds.NoRuns);

    // One per run, newest first. A run's row is found by its id's shape, so the messages under failed runs aren't counted.
    public ILocator Runs => page.GetByTestId(BackupsTestIds.RunRow());

    public async Task SaveAsync() => await Save.ClickAsync();

    public async Task BackUpNowAsync() => await RunNow.ClickAsync();

    public async Task ChooseFolderAsync(string path)
    {
        await Folder.ClickAsync();
        await FolderPath.FillAsync(path);
    }

    public async Task SetPassphraseAsync(string passphrase)
    {
        await Passphrase.FillAsync(passphrase);
        await PassphraseAgain.FillAsync(passphrase);
    }

    public async Task TestAsync() => await page.GetByTestId(BackupsTestIds.Test).ClickAsync();
}
