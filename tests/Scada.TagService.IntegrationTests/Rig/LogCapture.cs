using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Scada.TagService.IntegrationTests.Rig;

/// <summary>
/// Collects every log entry of the service under test, so a test can assert on its level and category.
/// </summary>
public sealed class LogCapture : ILoggerProvider
{
    private readonly ConcurrentQueue<Entry> _entries = new();

    /// <summary>The entries logged so far.</summary>
    public IReadOnlyCollection<Entry> Entries => _entries;

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <summary>One log entry.</summary>
    /// <param name="Category">Logger category.</param>
    /// <param name="Level">Log level.</param>
    /// <param name="Message">Formatted message.</param>
    public sealed record Entry(string Category, LogLevel Level, string Message);

    private sealed class Logger(LogCapture capture, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            capture._entries.Enqueue(new Entry(category, logLevel, formatter(state, exception)));
    }
}
