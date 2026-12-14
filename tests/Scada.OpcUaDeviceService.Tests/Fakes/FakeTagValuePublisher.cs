using System.Threading.Channels;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Broker-boundary fake: records every batch, optionally holds it back, and confirms a chosen number of messages.
/// </summary>
internal sealed class FakeTagValuePublisher : ITagValuePublisher
{
    private readonly Channel<TagValueChanged[]> _batches = Channel.CreateUnbounded<TagValueChanged[]>();

    public event Action? BrokerAvailable;

    public event Action? BrokerUnavailable;

    public string DeviceName { get; set; } = string.Empty;

    /// <summary>Awaited before a batch is confirmed. Null confirms at once.</summary>
    public Func<TagValueChanged[], Task>? Gate { get; set; }

    /// <summary>Number of confirmed messages per batch. Null confirms every message.</summary>
    public Func<TagValueChanged[], int>? Confirmed { get; set; }

    public void RaiseBrokerAvailable() => BrokerAvailable?.Invoke();

    public void RaiseBrokerUnavailable() => BrokerUnavailable?.Invoke();

    public ValueTask<int> PublishBatchAsync(IReadOnlyList<TagValueChanged> messages, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _valueBatchCount);
        return PublishAsync(messages, cancellationToken);
    }

    private async ValueTask<int> PublishAsync(IReadOnlyList<TagValueChanged> messages, CancellationToken cancellationToken)
    {
        var copy = messages.ToArray();
        _batches.Writer.TryWrite(copy);
        if (Gate is not null)
        {
            await Gate(copy).WaitAsync(cancellationToken);
        }

        return Confirmed?.Invoke(copy) ?? copy.Length;
    }

    /// <summary>Batches received on the priority path, in order.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<TagValueChanged[]> PriorityBatches { get; } = new();

    /// <summary>Number of batches received on the value path.</summary>
    public int ValueBatchCount => _valueBatchCount;

    private int _valueBatchCount;

    public ValueTask<int> PublishPriorityBatchAsync(IReadOnlyList<TagValueChanged> messages, CancellationToken cancellationToken)
    {
        PriorityBatches.Enqueue(messages.ToArray());
        return PublishAsync(messages, cancellationToken);
    }

    public async Task<TagValueChanged[]> NextBatchAsync()
        => await _batches.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

    public bool TryGetBatch(out TagValueChanged[] batch) => _batches.Reader.TryRead(out batch!);
}
