using Codex.Application.Features.Backups;
using Codex.TestSupport.Database;
using Dapper;
using Npgsql;
using ShipLean.Backups;
using ShipLean.Backups.Testing.Runs;

namespace Codex.WebApi.Tests.Backups;

// The package's promises for a queued run store, kept by BackupRunStore over Postgres.
[TestFixture]
public sealed class BackupRunStoreTests : QueuedBackupRunStoreContract
{
    private ClonedDatabase _database = null!;
    private NpgsqlDataSource _dataSource = null!;

    [OneTimeSetUp]
    public async Task CreateDatabaseAsync()
    {
        _database = await CodexDatabase.CloneSchemaAsync();
        _dataSource = NpgsqlDataSource.Create(_database.ConnectionString);
    }

    [OneTimeTearDown]
    public async Task DropDatabaseAsync()
    {
        await _dataSource.DisposeAsync();
        await _database.DisposeAsync();
    }

    protected override async Task<IBackupRunStore> CreateAsync()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("TRUNCATE backup_run");
        return new BackupRunStore(_dataSource);
    }

    protected override async Task<int> CountRowsAsync(IBackupRunStore store)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>("SELECT count(*)::int FROM backup_run");
    }
}
