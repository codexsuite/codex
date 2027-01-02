using Codex.Application.Database;
using Codex.Application.Features.Backups.Files;
using Codex.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups;

// The ShipLean.Backups package over Codex's database and tables. Every process gets the whole registration, since
// configuration is only read when services are resolved; Codex.WebApi's WorkerRoleServices starts the package's hosted
// services where CodexRole.RunsJobs is true. So the web app queues a run and the worker runs it, on its schedule too.
public sealed class BackupServices : IServiceModule
{
    // The key ring's folder name inside a run's archive.
    public const string KeyFolderName = "codex-keys";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddBackups(CodexBackups.Options)
            .UsePostgres(sp => sp.GetRequiredService<IConfiguration>()[DatabaseServices.ConnectionKey]
                ?? throw new InvalidOperationException($"{DatabaseServices.ConnectionKey} is not set."))
            .UseConfigReader<BackupConfigReader>()
            .UseQueuedRuns<BackupRunStore>(runsJobs: true)
            .UseFiles<BackupFileSource>()
            .AddFolder(KeyFolder);
    }

    private static BackupFolder? KeyFolder(IServiceProvider services)
    {
        var path = BackupSecrets.KeyFolderPath(
            services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>());
        return path is null ? null : new BackupFolder(KeyFolderName, path);
    }
}
