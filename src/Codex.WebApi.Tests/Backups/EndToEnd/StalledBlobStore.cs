using Codex.Contracts.Storage;

namespace Codex.WebApi.Tests.Backups.EndToEnd;

// A blob store that holds the first read of one key until it is released, which holds whoever is reading mid-way.
public sealed class StalledBlobStore(IBlobStore inner, string stallsOn) : IBlobStore
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Done once the key is being read; fails if nobody reads it in time.
    public Task Reached => WithinPatienceAsync(_reached.Task, CancellationToken.None);

    public void Release() => _released.TrySetResult();

    public async Task<BlobContent?> GetAsync(string key, CancellationToken cancellationToken)
    {
        if (key == stallsOn)
        {
            _reached.TrySetResult();
            await WithinPatienceAsync(_released.Task, cancellationToken);
        }

        return await inner.GetAsync(key, cancellationToken);
    }

    private async Task WithinPatienceAsync(Task step, CancellationToken cancellationToken)
    {
        var first = await Task.WhenAny(step, Task.Delay(Patience, cancellationToken));
        // A cancelled wait is a cancellation, not a time-out.
        await first;
        if (first != step)
        {
            throw new TimeoutException($"Nothing happened to the stalled read of {stallsOn} in {Patience.TotalSeconds} s.");
        }
    }

    public Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken) =>
        inner.PutAsync(key, content, contentType, cancellationToken);

    public Task<bool> DeleteAsync(string key, CancellationToken cancellationToken) => inner.DeleteAsync(key, cancellationToken);

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken) => inner.ExistsAsync(key, cancellationToken);
}
