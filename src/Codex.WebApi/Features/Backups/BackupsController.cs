using Codex.Application.Features.Backups.Admin;
using Codex.Contracts.Backups;
using Codex.Contracts.Errors;
using Codex.WebApi.Features.Auth;
using Codex.WebApi.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using ShipLean.Backups;

namespace Codex.WebApi.Features.Backups;

// The backups page's API (/settings/backups), admins only. No answer holds a secret. An empty JSON body reaches the
// service, which words the refusal.
// GET  /api/admin/backups          -> BackupsDto
// PUT  /api/admin/backups          SaveBackupsRequest -> BackupsDto
// POST /api/admin/backups/test     BackupDestinationRequest -> BackupTestDto, also for a failed test
// POST /api/admin/backups/schedule BackupScheduleRequest -> BackupScheduleDto, also for a bad schedule
// POST /api/admin/backups/run      -> 202 BackupsDto with the queued run in it
[Authorize(Policy = AuthServices.AdminPolicy)]
[Route("api/admin/backups")]
public sealed class BackupsController(
    BackupsQuery query, BackupSettingsCommands commands, BackupConnectionTest connection, BackupRunCommand runCommand,
    IBackupCron cron, TimeProvider clock) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<BackupsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(StatusCodes.Status403Forbidden)]
    public Task<BackupsDto> Read(CancellationToken ct) => query.ReadAsync(ct);

    [HttpPut]
    [ProducesResponseType<BackupsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiError>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiError>(StatusCodes.Status503ServiceUnavailable)]
    public Task<BackupsDto> Save([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SaveBackupsRequest? request, CancellationToken ct)
        => commands.SaveAsync(request, ct);

    [HttpPost("test")]
    [ProducesResponseType<BackupTestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiError>(StatusCodes.Status403Forbidden)]
    public Task<BackupTestDto> Test([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BackupDestinationRequest? request, CancellationToken ct)
        => connection.TestAsync(request, ct);

    [HttpPost("schedule")]
    [ProducesResponseType<BackupScheduleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(StatusCodes.Status403Forbidden)]
    public BackupScheduleDto Schedule([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BackupScheduleRequest? request)
        => BackupScheduleViews.From(request?.Cron ?? string.Empty, cron, clock.GetUtcNow());

    [HttpPost("run")]
    [ProducesResponseType<BackupsDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ApiError>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiError>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiError>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<AcceptedResult> Run(CancellationToken ct) => Accepted(await runCommand.RunAsync(ct));
}
