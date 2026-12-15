using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// One captured log entry with its structured properties.
/// </summary>
internal sealed record CapturedLogEntry(
    DateTimeOffset Timestamp,
    string Category,
    LogLevel Level,
    string Message,
    IReadOnlyDictionary<string, object?> Properties,
    Exception? Exception);

/// <summary>
/// Logger provider that the test adds to the service host. It keeps every structured log entry in memory.
/// </summary>
internal sealed class LogCapture : ILoggerProvider
{
    private readonly ConcurrentQueue<CapturedLogEntry> _entries = new();

    /// <summary>Every entry so far, in log order.</summary>
    public IReadOnlyList<CapturedLogEntry> Entries => _entries.ToArray();

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _entries);

    /// <summary>Writes every entry as one line each, for the test output.</summary>
    public string Dump()
    {
        var text = new StringBuilder();
        foreach (var entry in _entries)
        {
            text.Append(entry.Timestamp.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture))
                .Append(' ').Append(entry.Level)
                .Append(' ').Append(entry.Category)
                .Append(": ").Append(entry.Message);
            if (entry.Exception is not null)
            {
                text.Append(" | ").Append(entry.Exception.GetType().Name).Append(": ").Append(entry.Exception.Message);
            }

            text.AppendLine();
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class CapturingLogger(string category, ConcurrentQueue<CapturedLogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            // Copy: source-generated log states may be pooled and cleared after the call.
            var properties = new Dictionary<string, object?>();
            if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
            {
                foreach (var (key, value) in pairs)
                {
                    properties[key] = value;
                }
            }

            entries.Enqueue(new CapturedLogEntry(DateTimeOffset.UtcNow, category, logLevel, formatter(state, exception), properties, exception));
        }
    }
}
