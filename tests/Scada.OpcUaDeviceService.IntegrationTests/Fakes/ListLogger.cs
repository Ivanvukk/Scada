using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Scada.OpcUaDeviceService.IntegrationTests.Fakes;

/// <summary>
/// Logger that keeps every entry for assertions.
/// </summary>
internal sealed class ListLogger<T> : ILogger<T>
{
    private readonly Channel<LogLevel> _levels = Channel.CreateUnbounded<LogLevel>();

    public ConcurrentQueue<(LogLevel Level, Exception? Exception, string Message)> Entries { get; } = new();

    /// <summary>Waits for the next entry at <paramref name="level"/>.</summary>
    public async Task NextAsync(LogLevel level)
    {
        while (await _levels.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)) != level)
        {
        }
    }

    /// <summary>Structured properties of every entry, in log order.</summary>
    public ConcurrentQueue<IReadOnlyList<KeyValuePair<string, object?>>> Properties { get; } = new();

    public int Count(LogLevel level) => Entries.Count(e => e.Level == level);

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Entries.Enqueue((logLevel, exception, formatter(state, exception)));
        // Copy: source-generated log states may be pooled and cleared after the call.
        Properties.Enqueue(state is IEnumerable<KeyValuePair<string, object?>> properties ? properties.ToArray() : []);
        _levels.Writer.TryWrite(logLevel);
    }
}
