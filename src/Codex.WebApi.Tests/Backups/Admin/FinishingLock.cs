using Microsoft.Extensions.DependencyInjection;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Admin;

// A lock that is free when asked, because the run that held it has just succeeded.
public sealed class FinishingLock : IBackupLock
{
    private IServiceProvider _services = null!;

    // The run it finishes, and the time it gives it.
    public (Guid Id, DateTimeOffset At) Run { get; set; }

    public bool Finished { get; private set; }

    public void InstallIn(IServiceCollection services) => services.AddSingleton<IBackupLock>(provider =>
    {
        _services = provider;
        return this;
    });

    public async Task<bool> IsHeldAsync(CancellationToken cancellationToken)
    {
        var runs = _services.GetRequiredService<IBackupRunStore>();
        Finished |= await runs.SucceedAsync(Run.Id, new BackupOutcome(0, 0, 0), Run.At, cancellationToken);
        return false;
    }

    public Task<IBackupLease?> TryTakeAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}
