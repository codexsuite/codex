using Codex.Application.Storage;
using Codex.Contracts.Storage;
using Codex.TestSupport.Contracts;

namespace Codex.UnitTest.Contracts;

[TestFixture]
public class LocalDiskBlobStoreTests : BlobStoreContract
{
    private string _root = null!;

    [SetUp]
    public void CreateRoot() => _root = Path.Combine(Path.GetTempPath(), "codex-unit-blobs", Guid.NewGuid().ToString("N"));

    [TearDown]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    protected override IBlobStore Create() => new LocalDiskBlobStore(_root);

    [Test]
    public async Task PutAsync_WhenKeyTraverses_ShouldNotWriteOutsideTheRoot()
    {
        var store = Create();
        var outside = Path.Combine(Path.GetDirectoryName(_root)!, "escaped.txt");

        await Should.ThrowAsync<ArgumentException>(async () => await store.PutAsync(
            "../escaped.txt", new MemoryStream([1]), "text/plain", CancellationToken.None));

        File.Exists(outside).ShouldBeFalse();
    }

    [Test]
    public async Task Put_WhenTheWriteStops_ShouldLeaveNoFileUnderTheKey()
    {
        var store = Create();

        await Should.ThrowAsync<IOException>(async () => await store.PutAsync(
            "covers/a.png", new StoppingStream(), "image/png", CancellationToken.None));

        (await store.ExistsAsync("covers/a.png", CancellationToken.None)).ShouldBeFalse();
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Test]
    public async Task Put_WhenReplacingAndTheWriteStops_ShouldKeepTheOldBlobAndItsType()
    {
        var store = Create();
        await store.PutAsync("a.txt", new MemoryStream("one"u8.ToArray()), "text/plain", CancellationToken.None);

        await Should.ThrowAsync<IOException>(async () => await store.PutAsync(
            "a.txt", new StoppingStream(), "image/png", CancellationToken.None));

        var blob = (await store.GetAsync("a.txt", CancellationToken.None)).ShouldNotBeNull();
        await using var content = blob.Content;
        (await new StreamReader(content).ReadToEndAsync()).ShouldBe("one");
        blob.ContentType.ShouldBe("text/plain");
        Directory.GetFiles(_root).Length.ShouldBe(2);
    }

    [Test]
    public async Task Put_WhenTheKeyEndsInTmp_ShouldRefuseItAndStillReadOne()
    {
        var store = Create();

        await Should.ThrowAsync<ArgumentException>(async () => await store.PutAsync(
            "letters/letter.tmp", new MemoryStream([1]), "text/plain", CancellationToken.None));
        await File.WriteAllBytesAsync(Path.Combine(_root, "old.tmp"), [1]);

        var blob = (await store.GetAsync("old.tmp", CancellationToken.None)).ShouldNotBeNull();
        await blob.Content.DisposeAsync();
    }
}
