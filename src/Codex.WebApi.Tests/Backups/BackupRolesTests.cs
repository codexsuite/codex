using Codex.Application.Features.Print.Render;
using Codex.TestSupport.Fixtures;
using Codex.TestSupport.Hosting;
using Microsoft.Extensions.DependencyInjection;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups;

// A web app and a worker over one database and one key folder: the web app queues, the worker runs.
[TestFixture]
public class BackupRolesTests : ApiFixture
{
    // Three looks of the worker's queue poll, which a process that runs jobs would have made.
    private static readonly TimeSpan Watched = TimeSpan.FromSeconds(5);

    private readonly string _destination = BackupTestRuns.NewFolder();
    private Guid _runId;

    protected override CodexHostOptions HostOptions => new() { Role = CodexRole.Web };

    [OneTimeTearDown]
    public void DeleteDestination() => Directory.Delete(_destination, recursive: true);

    [Test, Order(1)]
    public async Task Roles_WhenWebOnly_ShouldQueueAndNotRun()
    {
        await BackupTestRuns.SaveFolderSettingsAsync(Host, _destination);
        _runId = (await BackupTestRuns.RequestAsync(Host)).Id;
        var runs = Host.Services.GetRequiredService<IBackupRunStore>();

        // The next test shows that this run does start once something may run it.
        await BackupTestRuns.HoldsForAsync(Watched, async () =>
            (await runs.RecentAsync(10, CancellationToken.None)).ShouldHaveSingleItem().State.ShouldBe(BackupRunState.Queued));
    }

    [Test, Order(2)]
    public async Task Roles_WhenAWorkerIsThere_ShouldRunWhatWebQueued()
    {
        await using var worker = CodexHost.Start(
            ConnectionString,
            options: new CodexHostOptions { Role = CodexRole.Worker, KeyFolder = Host.KeyFolder, DeletesFolders = false });

        var run = await BackupTestRuns.WaitForAsync(Host, _runId);

        run.Error.ShouldBeNull();
        run.State.ShouldBe(BackupRunState.Succeeded);
    }
}
