using System.Diagnostics;

namespace Codex.WebApi.Tests.Backups.Files;

// The built app run as the image runs it, `dotnet Codex.WebApi.dll <verb>`, with no CODEX_ setting but the ones given.
public static class RestoreProcess
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    public static async Task<(int Exit, string Output, string Error)> RunAsync(
        IReadOnlyDictionary<string, string> settings, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "Codex.WebApi.dll"), .. args])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        var inherited = start.Environment.Keys.Where(k => k.StartsWith("CODEX_", StringComparison.Ordinal)).ToList();
        inherited.ForEach(k => start.Environment.Remove(k));
        foreach (var (name, value) in settings)
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var patience = new CancellationTokenSource(Patience);
        try
        {
            await process.WaitForExitAsync(patience.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"The command is still running after {Patience.TotalSeconds} s: {await output}");
        }

        return (process.ExitCode, await output, await error);
    }
}
