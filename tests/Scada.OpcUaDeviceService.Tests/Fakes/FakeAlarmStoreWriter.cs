using System.Threading.Channels;
using Scada.EventStore;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Alarm store writer that keeps a copy of every batch it is given, and fails the first <see cref="FailuresLeft"/> calls.
/// </summary>
internal sealed class FakeAlarmStoreWriter : IAlarmStoreWriter
{
    private readonly Channel<AlarmRecord[]> _calls = Channel.CreateUnbounded<AlarmRecord[]>();

    /// <summary>Number of calls that still throw.</summary>
    public int FailuresLeft { get; set; }

    /// <summary>Batches given to the writer, failed ones included, in call order.</summary>
    public List<AlarmRecord[]> Batches { get; } = [];

    public Task WriteAsync(IReadOnlyList<AlarmRecord> records, CancellationToken ct)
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
            throw new InvalidOperationException("alarm store down");
        }

        return Task.CompletedTask;
    }

    /// <summary>Waits for the next call and returns its batch.</summary>
    public async Task<AlarmRecord[]> NextCallAsync() => await _calls.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
}
