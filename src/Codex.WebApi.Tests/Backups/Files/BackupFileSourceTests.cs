using System.Text;
using Codex.Application.Features.Backups.Files;
using Codex.Application.Storage;
using Codex.Contracts.Storage;
using Codex.TestSupport.Database;
using Npgsql;
using ShipLean.Backups;
using ShipLean.Backups.Testing.Copying;

namespace Codex.WebApi.Tests.Backups.Files;

// The package's contract for a file source, over Codex's rows and blob folder.
[TestFixture]
public class BackupFileSourceTests : BackupFileSourceContract
{
    private ClonedDatabase _database = null!;
    private NpgsqlDataSource _dataSource = null!;
    private LocalDiskBlobStore _blobs = null!;
    private BackupFileSource _source = null!;
    private string _root = null!;

    protected override IBackupFileSource Source => _source;

    protected override bool HasVersions => false;

    protected override bool HasDeletes => false;

    [SetUp]
    public async Task CreateSource()
    {
        _database = await CodexDatabase.CloneSeedAsync();
        _dataSource = NpgsqlDataSource.Create(_database.ConnectionString);
        _root = Path.Combine(Path.GetTempPath(), "codex-blobs", Guid.NewGuid().ToString("N"));
        _blobs = new LocalDiskBlobStore(_root);
        _source = new BackupFileSource(_dataSource, _blobs);
        // The seed's rows name files that aren't there; the contract opens every listed key.
        await using var db = await _database.OpenAsync();
        foreach (var key in await StoredFiles.KeysAsync(db))
        {
            await _blobs.PutAsync(key, new MemoryStream(Encoding.UTF8.GetBytes(key)), ContentType, CancellationToken.None);
        }
    }

    [TearDown]
    public async Task DeleteSource()
    {
        await _dataSource.DisposeAsync();
        await _database.DisposeAsync();
        Directory.Delete(_root, recursive: true);
    }

    protected override async Task AddAsync(string key, Stream content, string contentType)
    {
        await using var db = await _database.OpenAsync();
        await StoredFiles.AddAsync(db, _blobs, key, content, contentType);
    }

    // A key's bytes never change and no row goes, so the contract calls neither.
    protected override Task ReplaceAsync(string key, Stream content, string contentType) => throw new NotSupportedException();

    protected override Task DeleteAsync(string key) => throw new NotSupportedException();

    [Test]
    public void Rules_ShouldCopyEachFileOnceAndCountTheOnesThatAreGone()
    {
        (_source.Rules.Mode, _source.Rules.Versioned, _source.Rules.Unreadable)
            .ShouldBe((FileCopyMode.OneObjectPerFile, false, UnreadableFileRule.CountAndContinue));
    }

    [Test]
    public async Task List_WhenAnAssetIsArchived_ShouldStillNameItsFile()
    {
        var key = NewKey();
        await using (var db = await _database.OpenAsync())
        {
            await StoredFiles.AddAsync(db, _blobs, key, new MemoryStream([1]), ContentType, archived: true);
        }

        var listed = await KeysAsync();

        listed.ShouldContain(key);
    }

    [Test]
    public async Task List_WhenTwoRowsShareAKey_ShouldNameItOnce()
    {
        var copied = NewKey();
        var rendered = NewKey();
        await using (var db = await _database.OpenAsync())
        {
            var asset = await StoredFiles.RowAsync(db, copied);
            await StoredFiles.RowAsync(db, copied);
            await StoredFiles.RenditionRowAsync(db, asset, rendered);
            await StoredFiles.RowAsync(db, rendered);
        }

        var listed = await KeysAsync();

        listed.Count(k => k == copied).ShouldBe(1);
        listed.Count(k => k == rendered).ShouldBe(1);
    }

    [Test]
    public async Task Open_WhenTheContentTypeFileIsGone_ShouldGiveTheStoresDefaultType()
    {
        var key = NewKey();
        await AddAsync(key, new MemoryStream([1]), ContentType);
        File.Delete(Path.Combine(_root, key + ".content-type"));

        var opened = (await _source.OpenAsync(key, CancellationToken.None)).ShouldNotBeNull();

        await using var content = opened.Content;
        opened.ContentType.ShouldBe("application/octet-stream");
    }

    [TestCase(typeof(FileNotFoundException))]
    [TestCase(typeof(DirectoryNotFoundException))]
    public async Task Open_WhenTheFileGoesWhileItIsOpened_ShouldBeNull(Type gone)
    {
        var source = new BackupFileSource(_dataSource, new VanishingBlobStore((Exception)Activator.CreateInstance(gone)!));

        var opened = await source.OpenAsync("gone", CancellationToken.None);

        opened.ShouldBeNull();
    }

    private async Task<IReadOnlyList<string>> KeysAsync() =>
        await _source.ListAsync(CancellationToken.None).Select(file => file.Key).ToListAsync();
}
