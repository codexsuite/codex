using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Codex.WebApi.Tests.Backups;

// Keeps each line a host logs, with its level and its exception's text. InstallIn replaces the logger factory: the app's is Serilog's, which passes
// nothing on to an ILoggerProvider that is only registered.
public sealed class LevelledLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<(LogLevel Level, string Line)> _lines = new();

    public IEnumerable<string> Above(LogLevel level) => _lines.Where(l => l.Level > level).Select(l => l.Line);

    public void InstallIn(IServiceCollection services) =>
        services.AddSingleton<ILoggerFactory>(_ => LoggerFactory.Create(logging => logging
            .SetMinimumLevel(LogLevel.Trace)
            .AddProvider(this)));

    public IEnumerable<string> Lines => _lines.Select(l => l.Line);

    public ILogger CreateLogger(string categoryName) => new Capture(categoryName, _lines);

    public void Dispose()
    {
        // Nothing to release.
    }

    private sealed class Capture(string category, ConcurrentQueue<(LogLevel, string)> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var line = $"{category}: {formatter(state, exception)}";
            lines.Enqueue((logLevel, exception is null ? line : $"{line} {exception}"));
        }
    }
}
