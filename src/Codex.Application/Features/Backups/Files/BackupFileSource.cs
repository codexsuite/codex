using System.Runtime.CompilerServices;
using Codex.Contracts.Storage;
using Dapper;
using Npgsql;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups.Files;

// Every stored file a row names, archived ones too. The list comes from the database, never from walking the blob folder:
// the key ring can sit inside that folder, and so can what a stopped write left behind.
public sealed class BackupFileSource(NpgsqlDataSource dataSource, IBlobStore blobs) : IBackupFileSource
{
    // UNION names a key that several rows share once.
    private const string Keys = "SELECT storage_key FROM asset UNION SELECT storage_key FROM asset_rendition";

    // A key's bytes never change, so no versions. A file that is gone must not stop backups.
    public BackupFileRules Rules { get; } = new(CodexBackups.FilesMode, unreadable: UnreadableFileRule.CountAndContinue);

    public async IAsyncEnumerable<BackupFile> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Its own connection, held while the files are uploaded, with no transaction.
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await foreach (var key in connection.QueryUnbufferedAsync<string>(Keys).WithCancellation(cancellationToken))
        {
            yield return new BackupFile(key);
        }
    }

    // Nothing is ever removed from the bucket's copies of files.
    public IAsyncEnumerable<string> ListDeletedAsync(CancellationToken cancellationToken) => AsyncEnumerable.Empty<string>();

    public async Task<BackupFileContent?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            var blob = await blobs.GetAsync(key, cancellationToken);
            return blob is null ? null : new BackupFileContent(blob.Content, blob.ContentType);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // A rendition can be deleted between the store's check and its opening.
            return null;
        }
    }
}
