using System.Net.Http.Json;
using Codex.Application.Features.Backups;
using Codex.Application.Features.Print.Render;
using Codex.Contracts.Backups;
using Codex.TestSupport.Hosting;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Admin;

// A web host whose clock the test moves, over a database whose backup rows it empties first, with the rows a test writes
// through the package's own seams. Web, so nothing picks a run up.
public sealed class BackupAdminHost : IAsyncDisposable
{
    public const string Passphrase = "a made-up passphrase for tests";
    public const string SecretKey = "made-up-secret-key";

    public static readonly DateTimeOffset Start = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private BackupAdminHost(CodexHost host, FakeTimeProvider clock)
    {
        Host = host;
        Clock = clock;
        Client = host.CreateClient();
    }

    public CodexHost Host { get; }

    public FakeTimeProvider Clock { get; }

    public HttpClient Client { get; }

    public IBackupSettings Settings => Host.Services.GetRequiredService<IBackupSettings>();

    private IQueuedBackupRunStore Runs => Host.Services.GetRequiredService<IQueuedBackupRunStore>();

    public static async Task<BackupAdminHost> StartAsync(
        string connectionString, CodexHostOptions? options = null, Action<IServiceCollection>? services = null)
    {
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.ExecuteAsync("TRUNCATE backup_run, backup_settings");
        }

        return Another(connectionString, new FakeTimeProvider(Start), options, services);
    }

    // A second server on the same database, which keeps what is there.
    public static BackupAdminHost Another(
        string connectionString, FakeTimeProvider clock, CodexHostOptions? options = null, Action<IServiceCollection>? services = null)
    {
        options ??= new CodexHostOptions();
        var host = CodexHost.Start(connectionString, services, options with { Role = CodexRole.Web, Clock = clock });
        return new BackupAdminHost(host, clock);
    }

    public static BackupDestinationConfig S3(string? accessKeyId = "AKIAEXAMPLE", string? secretKey = SecretKey) => new(
        BackupDestinationConfig.S3Provider,
        new S3DestinationConfig("eu-west-1", null, "example-backups", "codex/", false, accessKeyId, secretKey));

    public Task SaveAsync(bool enabled = true, BackupDestinationConfig? destination = null, string? passphrase = Passphrase) =>
        Settings.SaveAsync(
            enabled, destination ?? BackupTestRuns.Folder("/mnt/made-up-share"), "0 2 * * *", 14, passphrase,
            CancellationToken.None);

    public async Task<BackupsDto> ReadAsync() => (await Client.GetFromJsonAsync<BackupsDto>("/api/admin/backups"))!;

    public async Task<Guid> QueuedAsync(TimeSpan ago, string? requestedBy = null)
    {
        var run = Run(ago, BackupTriggerKind.Manual, BackupRunState.Queued, requestedBy);
        (await Runs.TryAddQueuedAsync(run, CancellationToken.None)).ShouldBeTrue();
        return run.Id;
    }

    public async Task<Guid> RunningAsync(
        TimeSpan ago, string? requestedBy = null, BackupTriggerKind trigger = BackupTriggerKind.Manual)
    {
        var run = Run(ago, trigger, BackupRunState.Running, requestedBy);
        (await Runs.TryAddRunningAsync(run, CancellationToken.None)).ShouldBeNull();
        return run.Id;
    }

    public async Task<Guid> SucceededAsync(
        TimeSpan ago, TimeSpan? took = null, long databaseBytes = 1000, BackupOutcome? outcome = null,
        BackupTriggerKind trigger = BackupTriggerKind.Scheduled)
    {
        var id = await RunningAsync(ago, trigger: trigger);
        await Runs.RecordDatabaseAsync(id, $"codex/{id}", databaseBytes, CancellationToken.None);
        var finished = Clock.GetUtcNow() - ago + (took ?? TimeSpan.FromSeconds(12));
        (await Runs.SucceedAsync(id, outcome ?? new BackupOutcome(0, 0, 0), finished, CancellationToken.None)).ShouldBeTrue();
        return id;
    }

    public async Task<Guid> FailedAsync(TimeSpan ago, string error, TimeSpan? took = null, string? requestedBy = null)
    {
        var id = await RunningAsync(ago, requestedBy);
        var finished = Clock.GetUtcNow() - ago + (took ?? TimeSpan.FromMinutes(3));
        (await Runs.FailAsync(id, error, finished, CancellationToken.None)).ShouldBeTrue();
        return id;
    }

    // As a live run holds it.
    public async Task<IBackupLease> HoldLockAsync() =>
        (await Host.Services.GetRequiredService<IBackupLock>().TryTakeAsync(CancellationToken.None)).ShouldNotBeNull();

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Host.DisposeAsync();
    }

    private BackupRun Run(TimeSpan ago, BackupTriggerKind trigger, BackupRunState state, string? requestedBy)
    {
        var started = Clock.GetUtcNow() - ago;
        var scheduledFor = trigger == BackupTriggerKind.Scheduled ? started : (DateTimeOffset?)null;
        return new BackupRun(
            Guid.CreateVersion7(started), trigger, state, scheduledFor, started, null, requestedBy, 1, null, null, null, null,
            null, null, null, "test-host", "test-destination");
    }
}
