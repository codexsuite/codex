using Codex.Application.Storage;
using Microsoft.Extensions.Configuration;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups.Restore;

// Where restore-blobs puts files back: the app's own blob store, opened from configuration alone.
public sealed class BlobFileTarget : IBackupFileTarget
{
    private readonly LocalDiskBlobStore _blobs;

    public BlobFileTarget(IConfiguration configuration)
    {
        var root = configuration[StorageServices.BlobRootKey];
        _blobs = new LocalDiskBlobStore(string.IsNullOrWhiteSpace(root)
            ? throw new InvalidOperationException($"{StorageServices.BlobRootKey} is not set: set it to the folder that holds the files.")
            : root);
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken) => _blobs.ExistsAsync(key, cancellationToken);

    public Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken) =>
        _blobs.PutAsync(key, content, contentType, cancellationToken);
}
