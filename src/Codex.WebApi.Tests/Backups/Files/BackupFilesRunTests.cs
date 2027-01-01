using System.Net;
using Codex.Contracts;
using Codex.Contracts.Storage;
using Codex.TestSupport.Fixtures;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ShipLean.Backups;

namespace Codex.WebApi.Tests.Backups.Files;

// Real runs of the app with stored files. Each test backs up to a folder of its own, so it copies every file there is.
[TestFixture]
public class BackupFilesRunTests : ApiFixture
{
    private string _destination = null!;

    private IBlobStore Blobs => Host.Services.GetRequiredService<IBlobStore>();

    [SetUp]
    public void CreateDestination() => _destination = BackupTestRuns.NewFolder();

    [TearDown]
    public void DeleteDestination() => Directory.Delete(_destination, recursive: true);

    [Test, Order(1)]
    public async Task Run_WhenAFileIsMissing_ShouldSucceedAndCountIt()
    {
        await using var db = await OpenDatabaseAsync();
        await StoredFiles.AddAsync(db, Blobs, "run/present.txt", "here");
        await StoredFiles.RowAsync(db, "run/missing.txt");
        var (present, missing) = await CountAsync(db);

        var run = await BackupTestRuns.RunAsync(Host, _destination);

        run.Error.ShouldBeNull();
        run.State.ShouldBe(BackupRunState.Succeeded);
        present.ShouldBe(1);
        (run.FilesCopied, run.FilesMissing).ShouldBe((present, missing));
        FileObjects().ShouldHaveSingleItem().ShouldEndWith("run/present.txt.slbk");
    }

    [Test, Order(2)]
    public async Task Run_WhenRunTwice_ShouldUploadEachFileOnce()
    {
        await using var db = await OpenDatabaseAsync();
        await StoredFiles.AddAsync(db, Blobs, "run/second.txt", "more");
        var (present, _) = await CountAsync(db);

        var first = await BackupTestRuns.RunAsync(Host, _destination);
        var copies = FileObjects().ToDictionary(path => path, File.GetLastWriteTimeUtc);
        var second = await BackupTestRuns.RunAsync(Host, _destination);

        (first.FilesCopied, second.FilesCopied).ShouldBe((present, 0));
        second.State.ShouldBe(BackupRunState.Succeeded);
        copies.Count.ShouldBe(present);
        FileObjects().ToDictionary(path => path, File.GetLastWriteTimeUtc).ShouldBe(copies, ignoreOrder: true);
    }

    // The test host's own layout: the key ring's folder is inside the blob folder, as a self-hoster's may be.
    [Test, Order(3)]
    public async Task Run_WhenTheKeyFolderIsInsideTheBlobFolder_ShouldNotCopyKeysAsFiles()
    {
        await using var db = await OpenDatabaseAsync();
        var (present, _) = await CountAsync(db);

        var run = await BackupTestRuns.RunAsync(Host, _destination);

        Host.KeyFolder.ShouldNotBeNull().ShouldStartWith(Host.BlobRoot);
        Directory.GetFiles(Host.KeyFolder, "key-*.xml").ShouldNotBeEmpty();
        run.FilesCopied.ShouldBe(present);
        FileObjects().Count.ShouldBe(present);
        FileObjects().ShouldNotContain(path => path.Contains("key-", StringComparison.Ordinal));
    }

    // The store keeps ".tmp" for unfinished writes, and the package fails a run that lists such a key.
    [Test, Order(4)]
    public async Task Run_WhenALetterWasUploadedAsTmp_ShouldCopyItUnderAnotherName()
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("%PDF-1.4"u8.ToArray());
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        form.Add(file, "letter", "letter.tmp");
        using var response = await Client.PostAsync(
            $"/api/permission-requests/{SeedIds.PermissionRequests.TeamTopologies}/granted", form);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var db = await OpenDatabaseAsync();
        var key = await db.QuerySingleAsync<string>("SELECT storage_key FROM asset WHERE storage_key LIKE '%/permissions/%'");

        var run = await BackupTestRuns.RunAsync(Host, _destination);

        key.ShouldEndWith("/letter_tmp");
        run.Error.ShouldBeNull();
        FileObjects().ShouldContain(path => path.EndsWith("/letter_tmp.slbk", StringComparison.Ordinal));
    }

    private async Task<(int Present, int Missing)> CountAsync(NpgsqlConnection db)
    {
        var keys = await StoredFiles.KeysAsync(db);
        var present = keys.Count(key => File.Exists(Path.Combine(Host.BlobRoot, key)));
        return (present, keys.Count - present);
    }

    // What the runs wrote besides the database archives.
    private List<string> FileObjects() => Directory
        .GetFiles(_destination, "*", SearchOption.AllDirectories)
        .Where(path => !path.StartsWith(Path.Combine(_destination, "database"), StringComparison.Ordinal))
        .ToList();
}
