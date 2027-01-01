using Codex.Application.Features.Backups.Restore;
using Codex.Application.Storage;
using Microsoft.Extensions.Configuration;
using ShipLean.Backups;
using ShipLean.Backups.Testing.Copying;

namespace Codex.WebApi.Tests.Backups.Files;

// The package's contract for a restore target, over a real blob folder.
[TestFixture]
public class BlobFileTargetTests : BackupFileTargetContract
{
    private string _root = null!;

    [SetUp]
    public void CreateRoot() => _root = Path.Combine(Path.GetTempPath(), "codex-blobs", Guid.NewGuid().ToString("N"));

    [TearDown]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    protected override IBackupFileTarget Create() => new BlobFileTarget(Settings(_root));

    protected override async Task<BackupFileContent?> ReadAsync(IBackupFileTarget target, string key)
    {
        var blob = await new LocalDiskBlobStore(_root).GetAsync(key, CancellationToken.None);
        return blob is null ? null : new BackupFileContent(blob.Content, blob.ContentType);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Create_WhenTheBlobFolderIsNotSet_ShouldNameTheSetting(string? root)
    {
        Should.Throw<InvalidOperationException>(() => new BlobFileTarget(Settings(root))).Message.ShouldContain("CODEX_BLOB_ROOT");
    }

    private static IConfiguration Settings(string? root) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CODEX_BLOB_ROOT"] = root }).Build();
}
