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

    public ILocator FolderPath => page.GetByTestId(BackupsTestIds.FolderPath);

    public ILocator TestResult => page.GetByTestId(BackupsTestIds.TestResult);

    public ILocator Save => page.GetByTestId(BackupsTestIds.Save);

    public ILocator SaveError => page.GetByTestId(BackupsTestIds.SaveError);

    public ILocator Saved => page.GetByTestId(BackupsTestIds.Saved);

    public ILocator NoRuns => page.GetByTestId(BackupsTestIds.NoRuns);

    // One per run, newest first. A run's row is found by its id's shape, so the messages under failed runs aren't counted.
    public ILocator Runs => page.GetByTestId(BackupsTestIds.RunRow());

    public async Task ChooseFolderAsync(string path)
    {
        await page.GetByTestId(BackupsTestIds.Provider("folder")).ClickAsync();
        await FolderPath.FillAsync(path);
    }

    public async Task SetPassphraseAsync(string passphrase)
    {
        await page.GetByTestId(BackupsTestIds.Passphrase).FillAsync(passphrase);
        await page.GetByTestId(BackupsTestIds.PassphraseAgain).FillAsync(passphrase);
    }

    public async Task TestAsync() => await page.GetByTestId(BackupsTestIds.Test).ClickAsync();
}
