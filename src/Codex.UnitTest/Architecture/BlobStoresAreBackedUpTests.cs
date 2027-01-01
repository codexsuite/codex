using Codex.Application;
using Codex.Contracts;
using Codex.Contracts.Storage;
using Codex.Core;
using Codex.WebApi;

namespace Codex.UnitTest.Architecture;

// The backup lists files from the database and reads them through the one blob store there is. A second store has to be
// thought about before it ships.
[TestFixture]
public class BlobStoresAreBackedUpTests
{
    [Test]
    public void BlobStores_WhenOneIsAdded_ShouldBeDecided()
    {
        var stores = new[] { typeof(DisplayDate).Assembly, typeof(ICurrentUser).Assembly, ApplicationMarker.Assembly, typeof(ApiMarker).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IBlobStore)))
            .Select(type => type.FullName);

        stores.ShouldBe(
            ["Codex.Application.Storage.LocalDiskBlobStore"],
            "Decide whether a backup copies the new blob store's files, and say so in BackupServices. A store on S3 is never "
            + "copied to S3: leave it alone and tell the admin that the backup doesn't hold its files.");
    }
}
