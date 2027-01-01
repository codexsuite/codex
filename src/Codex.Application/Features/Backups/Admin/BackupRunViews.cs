using System.Globalization;
using Codex.Contracts.Backups;
using Codex.Core;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups.Admin;

// A run's row as the page's history shows it.
public static class BackupRunViews
{
    private static readonly string[] Units = ["B", "kB", "MB", "GB", "TB"];

    public static BackupRunDto From(BackupRun run, bool stopped, string? by, TimeProvider clock) => new(
        run.Id,
        run.StartedAt,
        DisplayDate.Relative(run.StartedAt, clock),
        run.Trigger == BackupTriggerKind.Scheduled,
        by,
        Result(run, stopped),
        run.FinishedAt is { } finished ? Took(finished - run.StartedAt) : null,
        Size(run),
        Files(run),
        run.PassphraseGeneration,
        run.PrunedAt is not null,
        stopped ? BackupStatusWords.Stopped : run.Error);

    private static string Result(BackupRun run, bool stopped) => run.State switch
    {
        BackupRunState.Queued => "queued",
        BackupRunState.Running => stopped ? "failed" : "running",
        BackupRunState.Succeeded => "done",
        BackupRunState.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(run), run.State, "The page shows no such run."),
    };

    private static string Took(TimeSpan took)
    {
        if (took < TimeSpan.FromMinutes(1))
        {
            return $"{Math.Max(0, (int)took.TotalSeconds)} s";
        }

        return took < TimeSpan.FromHours(1) ? $"{(int)took.TotalMinutes} min" : $"{(int)took.TotalHours} h {took.Minutes} min";
    }

    // The database's size is recorded before the files are copied, so a run that is still going has no size yet.
    private static string? Size(BackupRun run)
    {
        if (run.State == BackupRunState.Running || run.DatabaseBytes is not { } database)
        {
            return null;
        }

        double size = database + (run.FilesBytes ?? 0);
        var unit = 0;
        while (Math.Round(size, 1) >= 1000 && unit < Units.Length - 1)
        {
            size /= 1000;
            unit++;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{size:0.#} {Units[unit]}");
    }

    private static string? Files(BackupRun run)
    {
        if (run.FilesCopied is not { } copied)
        {
            return null;
        }

        return run.FilesMissing is > 0 and var missing ? $"{copied} new, {missing} missing" : $"{copied} new";
    }
}
