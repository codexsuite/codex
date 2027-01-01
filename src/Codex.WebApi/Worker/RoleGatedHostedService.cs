using Codex.Application.Features.Print.Render;

namespace Codex.WebApi.Worker;

// Starts the wrapped hosted service unless this process has the wrong role for it: web-only services don't start in the
// worker, and jobs-only services don't start where CodexRole.RunsJobs is false.
public sealed class RoleGatedHostedService(IHostedService inner, IConfiguration configuration) : IHostedService
{
    public IHostedService Inner { get; } = inner;

    public bool Runs =>
        (CodexRole.Of(configuration) != CodexRole.Worker || !WorkerRoleServices.WebOnly.Contains(Inner.GetType()))
        && (CodexRole.RunsJobs(configuration) || !WorkerRoleServices.JobsOnly.Contains(Inner.GetType()));

    public Task StartAsync(CancellationToken cancellationToken) => Runs ? Inner.StartAsync(cancellationToken) : Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Runs ? Inner.StopAsync(cancellationToken) : Task.CompletedTask;
}
