using System.Threading.Channels;
using Scada.EventStore;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Event store writer that keeps a copy of every batch it is given, and fails the first <see cref="FailuresLeft"/> calls.
/// </summary>
internal sealed class FakeEventStoreWriter : IEventStoreWriter
{
    private readonly Channel<EventRecord[]> _calls = Channel.CreateUnbounded<EventRecord[]>();

    /// <summary>Number of calls that still throw.</summary>
    public int FailuresLeft { get; set; }

    /// <summary>Batches given to the writer, failed ones included, in call order.</summary>
    public List<EventRecord[]> Batches { get; } = [];

    public Task WriteAsync(IReadOnlyList<EventRecord> records, CancellationToken ct)
    {
        var copy = records.ToArray();
        lock (Batches)
        {
            Batches.Add(copy);
        }

        _calls.Writer.TryWrite(copy);
        if (FailuresLeft > 0)
        {
            FailuresLeft--;
            throw new InvalidOperationException("event store down");
        }

        return Task.CompletedTask;
    }

    /// <summary>Waits for the next call and returns its batch.</summary>
    public async Task<EventRecord[]> NextCallAsync() => await _calls.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
}
