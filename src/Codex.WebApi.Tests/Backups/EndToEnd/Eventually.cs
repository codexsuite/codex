namespace Codex.WebApi.Tests.Backups.EndToEnd;

// A bounded poll for something the server does on its own.
public static class Eventually
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Between = TimeSpan.FromMilliseconds(100);

    public static async Task TrueAsync(Func<Task<bool>> done)
    {
        using var patience = new CancellationTokenSource(Patience);
        while (!await done())
        {
            await Task.Delay(Between, patience.Token);
        }
    }
}
