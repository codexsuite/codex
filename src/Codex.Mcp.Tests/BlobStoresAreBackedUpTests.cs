using Codex.Contracts.Storage;

namespace Codex.Mcp.Tests;

// The MCP process's part of the guard in Codex.UnitTest, which can't see this assembly: a store of its own has to be
// thought about before it ships.
[TestFixture]
public class BlobStoresAreBackedUpTests
{
    [Test]
    public void BlobStores_WhenOneIsAddedToTheMcpProcess_ShouldBeDecided()
    {
        var stores = typeof(StdioModules).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IBlobStore)))
            .Select(type => type.FullName);

        stores.ShouldBeEmpty("Decide whether a backup copies the new blob store's files, and say so in BackupServices.");
    }
}
