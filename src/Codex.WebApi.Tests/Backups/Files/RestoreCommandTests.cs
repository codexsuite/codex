using Codex.Application.Storage;
using Codex.Contracts.Storage;
using Codex.TestSupport.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Codex.WebApi.Tests.Backups.Files;

// The image's own commands, over a backup the app wrote.
[TestFixture]
public class RestoreCommandTests : ApiFixture
{
    private static readonly byte[] Image = [0x89, 0x50, 0x4E, 0x47, 0x00, 0xFF, 0x1A];

    private string _backup = null!;
    private string _work = null!;

    [OneTimeSetUp]
    public async Task WriteABackupAsync()
    {
        _backup = BackupTestRuns.NewFolder();
        var blobs = Host.Services.GetRequiredService<IBlobStore>();
        await using var db = await OpenDatabaseAsync();
        await StoredFiles.AddAsync(db, blobs, "books/a/cover.png", new MemoryStream(Image), "image/png");
        await StoredFiles.AddAsync(db, blobs, "books/a/notes.md", "# notes", "text/markdown");
        var run = await BackupTestRuns.RunAsync(Host, _backup);
        run.Error.ShouldBeNull();
        run.FilesCopied.ShouldBe(2);
    }

    [OneTimeTearDown]
    public void DeleteBackup() => Directory.Delete(_backup, recursive: true);

    [SetUp]
    public void CreateWork() => _work = BackupTestRuns.NewFolder();

    [TearDown]
    public void DeleteWork() => Directory.Delete(_work, recursive: true);

    [Test]
    public async Task RestoreBlobs_WhenRunOnABackup_ShouldBringBackBytesAndContentTypes()
    {
        var settings = Settings(BackupTestRuns.Passphrase, _work);

        var first = await RestoreProcess.RunAsync(settings, "restore-blobs", "--in", _backup);
        var second = await RestoreProcess.RunAsync(settings, "restore-blobs", "--in", _backup);

        first.Exit.ShouldBe(0, first.Error);
        first.Output.ShouldContain("Restored 2, skipped 0");
        second.Exit.ShouldBe(0, second.Error);
        second.Output.ShouldContain("Restored 0, skipped 2");
        var restored = new LocalDiskBlobStore(_work);
        var image = await StoredFiles.ReadAsync(restored, "books/a/cover.png");
        image.Bytes.ShouldBe(Image);
        image.ContentType.ShouldBe("image/png");
        var notes = await StoredFiles.ReadAsync(restored, "books/a/notes.md");
        System.Text.Encoding.UTF8.GetString(notes.Bytes).ShouldBe("# notes");
        notes.ContentType.ShouldBe("text/markdown");
    }

    [Test]
    public async Task RestoreBlobs_WhenThePassphraseIsWrong_ShouldFailAndWriteNothing()
    {
        var result = await RestoreProcess.RunAsync(Settings("another made-up passphrase", _work), "restore-blobs", "--in", _backup);

        result.Exit.ShouldBe(1, result.Error);
        result.Output.ShouldContain("failed 2");
        Directory.GetFiles(_work, "*", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Test]
    public async Task RestoreBlobs_WhenTheBlobFolderIsNotSet_ShouldNameTheSetting()
    {
        var settings = new Dictionary<string, string> { ["CODEX_BACKUP_PASSPHRASE"] = BackupTestRuns.Passphrase };

        var result = await RestoreProcess.RunAsync(settings, "restore-blobs", "--in", _backup);

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("CODEX_BLOB_ROOT is not set");
    }

    // No database setting, and standard output holds only what the command says: no start-up line of the app.
    [Test]
    public async Task Commands_WhenRun_ShouldNotStartTheApp()
    {
        var settings = Settings(BackupTestRuns.Passphrase, Path.Combine(_work, "blobs"));
        var archive = Directory.GetFiles(Path.Combine(_backup, "database")).ShouldHaveSingleItem();
        var tar = Path.Combine(_work, "run.tar");

        var decrypt = await RestoreProcess.RunAsync(settings, "decrypt-backup", "--in", archive, "--out", tar);
        var restore = await RestoreProcess.RunAsync(settings, "restore-blobs", "--in", _backup);
        var usage = await RestoreProcess.RunAsync(settings, "decrypt-backup");

        decrypt.Exit.ShouldBe(0, decrypt.Error);
        new FileInfo(tar).Length.ShouldBeGreaterThan(0);
        restore.Exit.ShouldBe(0, restore.Error);
        usage.Exit.ShouldBe(2);
        usage.Error.ShouldContain("Usage:");
        usage.Output.ShouldBeEmpty();
        (decrypt.Output + restore.Output).ShouldNotContain("[");
    }

    private static Dictionary<string, string> Settings(string passphrase, string blobRoot) => new()
    {
        ["CODEX_BACKUP_PASSPHRASE"] = passphrase,
        ["CODEX_BLOB_ROOT"] = blobRoot,
    };
}
