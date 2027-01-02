using Codex.Application.Features.Backups;
using Codex.TestSupport.Hosting;
using Microsoft.Extensions.DependencyInjection;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups;

// Runs a real backup to a folder of the test's own. The host must run jobs, or another host on its database must.
public static class BackupTestRuns
{
    public const string Passphrase = "a made-up passphrase for tests";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan Between = TimeSpan.FromMilliseconds(100);

    // A new empty folder under /tmp, for the test to delete.
    // Not under TMPDIR: PgTools' wrapper sees only /tmp.
    public static string NewFolder() =>
        Directory.CreateDirectory(Path.Combine("/tmp", $"codex-backup-dest-{Guid.NewGuid():N}")).FullName;

    // The schedule is off unless asked for, so nothing runs that the test didn't ask for. A null passphrase keeps the
    // saved one; any other starts a new generation.
    public static Task SaveFolderSettingsAsync(
        CodexHost host, string folder, string? passphrase = Passphrase, bool enabled = false, int keep = 14) =>
        host.Services.GetRequiredService<IBackupSettings>().SaveAsync(
            enabled, Folder(folder), "0 2 * * *", keep, passphrase, CancellationToken.None);

    public static BackupDestinationConfig Folder(string path) =>
        new(BackupDestinationConfig.FolderProvider, null, new FolderDestinationConfig(path));

    // "Back up now": the queued run.
    public static async Task<BackupRun> RequestAsync(CodexHost host, string? requestedBy = null)
    {
        var result = await host.Services.GetRequiredService<IBackupTrigger>()
            .RequestAsync(BackupTriggerKind.Manual, requestedBy, scheduledFor: null, CancellationToken.None);
        return result.Run ?? throw new InvalidOperationException($"The run was refused: {result.Refusal}.");
    }

    // The run's row once it has succeeded or failed.
    public static async Task<BackupRun> WaitForAsync(CodexHost host, Guid runId)
    {
        var runs = host.Services.GetRequiredService<IBackupRunStore>();
        using var patience = new CancellationTokenSource(Patience);
        while (true)
        {
            var run = (await runs.RecentAsync(100, patience.Token)).Single(r => r.Id == runId);
            if (run.State is BackupRunState.Succeeded or BackupRunState.Failed)
            {
                return run;
            }

            if (patience.IsCancellationRequested)
            {
                throw new TimeoutException($"The backup run is still {run.State} after {Patience.TotalSeconds} s.");
            }

            await Task.Delay(Between, CancellationToken.None);
        }
    }

    // For a test that something does not happen: checks again and again for as long as it could have. Such a test also
    // shows that it would have seen it.
    public static async Task HoldsForAsync(TimeSpan window, Func<Task> check)
    {
        using var watched = new CancellationTokenSource(window);
        while (!watched.IsCancellationRequested)
        {
            await check();
            await Task.Delay(Between, CancellationToken.None);
        }
    }

    // Saves the folder settings, asks for a run and waits for it. The passphrase is set only when nothing is saved yet, so
    // runs one after another share a generation.
    public static async Task<BackupRun> RunAsync(CodexHost host, string folder)
    {
        var saved = await host.Services.GetRequiredService<IBackupSettings>().ReadAsync(CancellationToken.None);
        await SaveFolderSettingsAsync(host, folder, saved is null ? Passphrase : null);
        var queued = await RequestAsync(host);
        return await WaitForAsync(host, queued.Id);
    }
}
