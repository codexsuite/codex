namespace Codex.UnitTest.Contracts;

// Gives a few bytes and then fails, as an upload that breaks off does.
public sealed class StoppingStream : MemoryStream
{
    private bool _given;

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_given)
        {
            return ValueTask.FromException<int>(new IOException("The write stopped."));
        }

        _given = true;
        buffer.Span[0] = 1;
        return ValueTask.FromResult(1);
    }

    // Stream's own CopyToAsync reads through ReadAsync; MemoryStream's would copy its buffer instead.
    public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
    {
        var buffer = new byte[bufferSize];
        int read;
        while ((read = await ReadAsync(buffer, cancellationToken)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }
}
