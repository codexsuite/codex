using System.Text;
using Codex.Contracts;
using Codex.Contracts.Storage;
using Dapper;
using Npgsql;

namespace Codex.WebApi.Tests.Backups.Files;

// Files the way the app keeps them: the blob first, then the row that names its key.
public static class StoredFiles
{
    public static async Task AddAsync(
        NpgsqlConnection db, IBlobStore blobs, string key, Stream content, string contentType, bool archived = false)
    {
        await blobs.PutAsync(key, content, contentType, CancellationToken.None);
        await RowAsync(db, key, contentType, archived);
    }

    public static Task AddAsync(NpgsqlConnection db, IBlobStore blobs, string key, string text, string contentType = "text/plain") =>
        AddAsync(db, blobs, key, new MemoryStream(Encoding.UTF8.GetBytes(text)), contentType);

    public static Task<Guid> RowAsync(NpgsqlConnection db, string key, string contentType = "text/plain", bool archived = false) =>
        db.QuerySingleAsync<Guid>(
            """
            INSERT INTO asset (owner_id, kind, filename, mime, bytes, storage_key, archived_at)
            VALUES (@owner, 'document', 'stored.bin', @contentType, 1, @key, CASE WHEN @archived THEN now() END)
            RETURNING id
            """,
            new { owner = SeedIds.Users.Jd, key, contentType, archived });

    public static Task RenditionRowAsync(NpgsqlConnection db, Guid assetId, string key) =>
        db.ExecuteAsync(
            """
            INSERT INTO asset_rendition (asset_id, purpose, mime, width_px, height_px, bytes, storage_key)
            VALUES (@assetId, 'web', 'image/webp', 1, 1, 1, @key)
            """,
            new { assetId, key });

    // Every key the backup is to copy.
    public static async Task<IReadOnlyList<string>> KeysAsync(NpgsqlConnection db) =>
        (await db.QueryAsync<string>("SELECT storage_key FROM asset UNION SELECT storage_key FROM asset_rendition")).AsList();

    public static async Task<(byte[] Bytes, string ContentType)> ReadAsync(IBlobStore blobs, string key)
    {
        var blob = (await blobs.GetAsync(key, CancellationToken.None)).ShouldNotBeNull();
        await using var content = blob.Content;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy);
        return (copy.ToArray(), blob.ContentType);
    }
}
