using Microsoft.Extensions.Options;
using Scada.EventStore;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// Alarm change records of the device that wait to be written into the alarm store.
/// One loop writes them in batches and retries a failed batch until it is stored.
/// </summary>
// SDS-CMP-205, SDS-CMP-210 — Alarm queue singleton on the shared record queue
public sealed class AlarmQueue : RecordQueue<AlarmRecord>
{
    /// <summary>
    /// Capacity of the alarm channel in alarm change records.
    /// </summary>
    // SDS-CMP-205 — Fixed alarm channel capacity of 10,000
    internal const int Capacity = 10_000;

    private readonly IAlarmStoreWriter _writer;
    private readonly ILogger<AlarmQueue> _logger;

    /// <summary>
    /// Creates the queue and its bounded alarm channel.
    /// </summary>
    /// <param name="writer">Writer of the alarm store.</param>
    /// <param name="options">Publishing options, for the batch size.</param>
    /// <param name="timeProvider">Clock of the retry delay.</param>
    /// <param name="logger">Logger for overflow and write failures.</param>
    public AlarmQueue(IAlarmStoreWriter writer, IOptions<PublishingOptions> options, TimeProvider timeProvider, ILogger<AlarmQueue> logger)
        : base(Capacity, options.Value.MaxBatchSize, timeProvider)
    {
        _writer = writer;
        _logger = logger;
    }

    // SDS-CMP-205 — Batch to IAlarmStoreWriter.WriteAsync
    private protected override Task WriteAsync(IReadOnlyList<AlarmRecord> batch, CancellationToken cancellationToken)
        => _writer.WriteAsync(batch, cancellationToken);

    // SDS-CMP-206 — Alarm queue overflow start entry
    private protected override void LogOverflowStarted() => OpcUaLog.AlarmQueueOverflowStarted(_logger, DeviceName);

    // SDS-CMP-206 — Alarm queue overflow end entry with the count
    private protected override void LogOverflowEnded(long dropped) => OpcUaLog.AlarmQueueOverflowEnded(_logger, DeviceName, dropped);

    // SDS-CMP-207 — Alarm store write failure entry
    private protected override void LogWriteFailed(Exception exception) => OpcUaLog.AlarmStoreWriteFailed(_logger, exception, DeviceName);
}
