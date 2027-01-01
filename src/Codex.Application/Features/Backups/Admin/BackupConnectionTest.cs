using Agoda.IoC.Core;
using Codex.Contracts.Backups;
using Microsoft.Extensions.Logging;
using ShipLean.Backups;

namespace Codex.Application.Features.Backups.Admin;

// "Test connection": writes, reads and deletes a small object at the destination, from this process.
[RegisterPerRequest]
public sealed class BackupConnectionTest(
    IBackupSettings settings, IBackupDestinationFactory destinations, TimeProvider clock, ILogger<BackupConnectionTest> logger)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public async Task<BackupTestDto> TestAsync(BackupDestinationRequest? request, CancellationToken cancellationToken)
    {
        var saved = await settings.ReadAsync(cancellationToken);
        var destination = BackupDestinationInput.Check(request, saved);
        if (destination.S3 is { AccessKeyId: not null, SecretKey: null } s3)
        {
            destination = destination with { S3 = s3 with { SecretKey = saved!.Destination.S3!.SecretKey } };
        }

        using var limit = new CancellationTokenSource(Limit, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            await using var target = destinations.Create(destination);
            // On another thread and left behind at the limit: a hung share blocks in calls that take no cancellation.
            var probing = Task.Run(() => target.ProbeAsync(either.Token), either.Token);
            await Task.WhenAny(probing, Task.Delay(Timeout.InfiniteTimeSpan, either.Token));
            either.Token.ThrowIfCancellationRequested();
            var probe = await probing;
            return new BackupTestDto(probe.Ok, probe.Message);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return new BackupTestDto(false, "The destination did not answer within 30 seconds.");
        }
        catch (Exception unexpected) when (!cancellationToken.IsCancellationRequested)
        {
            Report(unexpected.GetType().Name);
            return new BackupTestDto(false, "The test failed. Check the destination and try again.");
        }
    }

    // The type only: the message of an unknown exception may hold a secret.
    private void Report(string error) => logger.LogError("The backup destination test failed ({Error})", error);
}
