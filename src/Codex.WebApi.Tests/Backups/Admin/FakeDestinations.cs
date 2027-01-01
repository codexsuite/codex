using System.Collections.Concurrent;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Admin;

// A destination that answers, hangs or throws, and remembers what it was made from.
public sealed class FakeDestinations : IBackupDestinationFactory, IBackupDestination
{
    private readonly ConcurrentQueue<string> _steps = new();

    public bool Hangs { get; init; }

    // Waits until it is cancelled, then removes its test object, which takes until CleanUp is set.
    public bool CleansUp { get; init; }

    public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource CleanUp { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Gone { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Steps => string.Join(", ", _steps);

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

        if (CleansUp)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            finally
            {
                Cancelled.TrySetResult();
                await CleanUp.Task;
                _steps.Enqueue("cleaned up");
            }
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
        _steps.Enqueue("disposed");
        Gone.TrySetResult();
        return ValueTask.CompletedTask;
    }
}
