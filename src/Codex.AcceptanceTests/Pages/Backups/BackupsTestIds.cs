using System.Text.RegularExpressions;

namespace Codex.AcceptanceTests.Pages.Backups;

// Mirror of src/Codex.Client/src/features/backups/testIds.ts (prefix backups-).
public static partial class BackupsTestIds
{
    public const string Page = "backups-page";
    public const string Pill = "backups-pill";
    public const string Detail = "backups-detail";
    public const string RunNow = "backups-run-now";
    public const string RunError = "backups-run-error";
    public const string FolderPath = "backups-folder-path";
    public const string Test = "backups-test";
    public const string TestResult = "backups-test-result";
    public const string Enabled = "backups-enabled";
    public const string Cron = "backups-cron";
    public const string CronHint = "backups-cron-hint";
    public const string Keep = "backups-keep";
    public const string Passphrase = "backups-passphrase";
    public const string PassphraseAgain = "backups-passphrase-again";
    public const string Save = "backups-save";
    public const string SaveDone = "backups-save-done";
    public const string SaveError = "backups-save-error";
    public const string Saved = "backups-saved";
    public const string Runs = "backups-runs";
    public const string NoRuns = "backups-no-runs";

    [GeneratedRegex("^backups-run-[0-9a-f-]{36}$")]
    public static partial Regex RunRow();

    public static string Provider(string provider) => $"backups-provider-{provider}";
}
