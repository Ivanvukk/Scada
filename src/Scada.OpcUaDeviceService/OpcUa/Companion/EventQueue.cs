using Microsoft.Extensions.Options;
using Scada.EventStore;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// Event records of the device that wait to be written into the event store.
/// One loop writes them in batches and retries a failed batch until it is stored.
/// </summary>
// SDS-CMP-194, SDS-CMP-204 — Event queue singleton on the shared record queue
public sealed class EventQueue : RecordQueue<EventRecord>
{
    /// <summary>
    /// Capacity of the event channel in event records.
    /// </summary>
    // SDS-CMP-182 — Fixed event channel capacity of 10,000
    internal const int Capacity = 10_000;

    private readonly IEventStoreWriter _writer;
    private readonly ILogger<EventQueue> _logger;

    /// <summary>
    /// Creates the queue and its bounded event channel.
    /// </summary>
    /// <param name="writer">Writer of the event store.</param>
    /// <param name="options">Publishing options, for the batch size.</param>
    /// <param name="timeProvider">Clock of the retry delay.</param>
    /// <param name="logger">Logger for overflow and write failures.</param>
    public EventQueue(IEventStoreWriter writer, IOptions<PublishingOptions> options, TimeProvider timeProvider, ILogger<EventQueue> logger)
        : base(Capacity, options.Value.MaxBatchSize, timeProvider)
    {
        _writer = writer;
        _logger = logger;
    }

    // SDS-CMP-183 — Batch to IEventStoreWriter.WriteAsync with the stopping token
    private protected override Task WriteAsync(IReadOnlyList<EventRecord> batch, CancellationToken cancellationToken)
        => _writer.WriteAsync(batch, cancellationToken);

    // SDS-CMP-186 — Event queue overflow start entry
    private protected override void LogOverflowStarted() => OpcUaLog.EventQueueOverflowStarted(_logger, DeviceName);

    // SDS-CMP-187 — Event queue overflow end entry with the count
    private protected override void LogOverflowEnded(long dropped) => OpcUaLog.EventQueueOverflowEnded(_logger, DeviceName, dropped);

    // SDS-CMP-192 — Event store write failure entry
    private protected override void LogWriteFailed(Exception exception) => OpcUaLog.EventStoreWriteFailed(_logger, exception, DeviceName);
}
