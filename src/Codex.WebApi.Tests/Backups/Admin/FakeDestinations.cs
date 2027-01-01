using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Admin;

// A destination that answers, hangs or throws, and remembers what it was made from.
public sealed class FakeDestinations : IBackupDestinationFactory, IBackupDestination
{
    public bool Hangs { get; init; }

    public Exception? Failure { get; init; }

    public BackupDestinationConfig? Created { get; private set; }

    public bool Disposed { get; private set; }

    public TaskCompletionSource Probed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IBackupDestination Create(BackupDestinationConfig config)
    {
        Created = config;
        return this;
    }

    // Like a hung share, it takes no notice of the cancellation.
    public async Task<BackupProbeResult> ProbeAsync(CancellationToken cancellationToken)
    {
        Probed.TrySetResult();
        if (Failure is not null)
        {
            throw Failure;
        }

        if (Hangs)
        {
            await new TaskCompletionSource().Task;
        }

        return new BackupProbeResult(true, null, "The probe's own words.");
    }

    public Task PutAsync(string key, Stream content, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task DeleteAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

    public IAsyncEnumerable<BackupObject> ListAsync(string prefix, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}
