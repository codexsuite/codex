using System.Diagnostics;
using System.Globalization;
using Codex.TestSupport.Database;
using Codex.TestSupport.Hosting;
using Npgsql;

namespace Codex.WebApi.Tests.Backups.EndToEnd;

// A new, empty database that pg_restore has filled from a dump. Disposing drops it.
public sealed class RestoredDatabase : IAsyncDisposable
{
    private static readonly TimeSpan RestoreLimit = TimeSpan.FromSeconds(60);

    private readonly NpgsqlConnectionStringBuilder _server;

    private RestoredDatabase(NpgsqlConnectionStringBuilder server) => _server = server;

    public string ConnectionString => _server.ConnectionString;

    // serverOf is any connection string to the server. The dump must be under /tmp, which is all PgTools' wrapper sees.
    public static async Task<RestoredDatabase> FromAsync(string serverOf, string dump)
    {
        // Named like a test clone, so that one a killed run leaves behind is cleaned up with them.
        var stamp = TimeProvider.System.GetUtcNow().ToString("yyMMddHHmm", CultureInfo.InvariantCulture);
        var name = $"codex_t_{stamp}_{Guid.NewGuid():N}"[..28];
        var restored = new RestoredDatabase(new NpgsqlConnectionStringBuilder(serverOf) { Database = name });
        await restored.OnServerAsync(
            $"CREATE DATABASE \"{name}\" TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER libc LOCALE '{CodexDatabase.Locale}'");
        try
        {
            await restored.RestoreAsync(dump);
        }
        catch
        {
            // The caller never gets the object, so nobody else would drop the database.
            await restored.DisposeAsync();
            throw;
        }

        return restored;
    }

    public async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    public async ValueTask DisposeAsync()
    {
        await using (var own = new NpgsqlConnection(ConnectionString))
        {
            NpgsqlConnection.ClearPool(own);
        }

        await OnServerAsync($"DROP DATABASE IF EXISTS \"{_server.Database}\" WITH (FORCE)");
    }

    private async Task OnServerAsync(string sql)
    {
        var maintenance = new NpgsqlConnectionStringBuilder(ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(maintenance.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    // The guide's command, with the server in the PG* variables.
    private async Task RestoreAsync(string dump)
    {
        var start = new ProcessStartInfo(
            PgTools.PgRestore, ["--no-owner", "--no-privileges", "--exit-on-error", "-d", _server.Database!, dump])
        {
            RedirectStandardError = true,
        };
        start.Environment["PGHOST"] = _server.Host;
        start.Environment["PGPORT"] = _server.Port.ToString(CultureInfo.InvariantCulture);
        start.Environment["PGUSER"] = _server.Username;
        start.Environment["PGPASSWORD"] = _server.Password;
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(RestoreLimit);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"pg_restore was still running after {RestoreLimit.TotalSeconds} s and was killed.");
        }

        process.ExitCode.ShouldBe(0, await error);
    }
}
