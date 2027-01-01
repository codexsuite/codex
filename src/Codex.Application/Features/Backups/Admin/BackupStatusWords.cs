namespace Codex.Application.Features.Backups.Admin;

// The sentences of the page's status line. A sentence whose value is missing is left out.
public static class BackupStatusWords
{
    public const string NeedsKeyFolder =
        "Backups need a key folder to keep the passphrase in. Set CODEX_DATA_PROTECTION_DIR to the same folder on the web "
        + "app and the worker, then restart both.";

    public const string NotSetUp = "Nothing is backed up yet. Choose a destination and a passphrase, then save.";

    public const string Stopped = "The backup stopped before it finished.";

    private const string Unreadable = "Codex can't read the saved passphrase with this server's key folder.";

    private const string CheckTheWorker = "Check that the Codex worker is running.";

    public static string Locked(bool hasSecretKey) => hasSecretKey
        ? $"{Unreadable} Type the passphrase and the secret key again and save. No backup runs until then."
        : $"{Unreadable} Type it again and save. No backup runs until then.";

    public static string Queued(string ago, string? name) =>
        $"Asked for {ago}{By(name)}. The worker starts it within a few seconds.";

    public static string Waiting(string ago) => $"Nothing has picked up the backup asked for {ago}. {CheckTheWorker}";

    public static string Running(string ago, string? name) => $"Started {ago}{By(name)}.";

    public static string Failing(string? message, string? lastSuccessAgo) => Sentences(message, LastSuccess(lastSuccessAgo));

    public static string Overdue(string? lastSuccessAgo) =>
        Sentences($"A scheduled backup did not run. {CheckTheWorker}", LastSuccess(lastSuccessAgo));

    public static string NeverRun(bool enabled, string? next)
    {
        if (!enabled)
        {
            return "The schedule is off. Nothing is backed up until you press Back up now.";
        }

        return next is null ? string.Empty : $"First backup {next}, or back up now.";
    }

    public static string Ok(string ago, int filesMissing, bool enabled, string? next)
    {
        var missing = filesMissing switch
        {
            <= 0 => string.Empty,
            1 => ", with 1 file missing",
            _ => $", with {filesMissing} files missing",
        };
        var then = next is null ? null : $"Next one {next}.";
        return Sentences($"Last backup {ago}{missing}.", enabled ? then : "The schedule is off.");
    }

    private static string By(string? name) => name is null ? string.Empty : $" by {name}";

    private static string? LastSuccess(string? ago) => ago is null ? null : $"Last success {ago}.";

    private static string Sentences(params string?[] sentences) => string.Join(' ', sentences.Where(s => s is not null));
}
