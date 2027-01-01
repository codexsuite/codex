using Codex.Contracts.Storage;

namespace Codex.WebApi.Tests.Backups.Files;

// A file that is deleted between the store's check and its opening.
public sealed class VanishingBlobStore(Exception gone) : IBlobStore
{
    public Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<BlobContent?> GetAsync(string key, CancellationToken cancellationToken) => Task.FromException<BlobContent?>(gone);

    public Task<bool> DeleteAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();
}
