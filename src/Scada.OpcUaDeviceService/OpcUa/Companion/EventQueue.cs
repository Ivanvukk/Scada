using System.Threading.Channels;
using Microsoft.Extensions.Options;
using Scada.EventStore;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// Event records of the device that wait to be written into the event store.
/// One loop writes them in batches and retries a failed batch until it is stored.
/// </summary>
// SDS-CMP-194, SDS-CMP-182 — Bounded event queue singleton with its writer loop
public sealed class EventQueue : BackgroundService
{
    /// <summary>
    /// Capacity of the event channel in event records.
    /// </summary>
    // SDS-CMP-182 — Fixed event channel capacity of 10,000
    internal const int Capacity = 10_000;

    private readonly IEventStoreWriter _writer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EventQueue> _logger;
    private readonly int _maxBatchSize;
    private readonly Channel<EventRecord> _records;
    private volatile string _deviceName = string.Empty;
    private long _episodeDropped;

    /// <summary>
    /// Creates the queue and its bounded event channel.
    /// </summary>
    /// <param name="writer">Writer of the event store.</param>
    /// <param name="options">Publishing options, for the batch size.</param>
    /// <param name="timeProvider">Clock of the retry delay.</param>
    /// <param name="logger">Logger for overflow and write failures.</param>
    public EventQueue(IEventStoreWriter writer, IOptions<PublishingOptions> options, TimeProvider timeProvider, ILogger<EventQueue> logger)
    {
        _writer = writer;
        _timeProvider = timeProvider;
        _logger = logger;
        _maxBatchSize = options.Value.MaxBatchSize;

        // SDS-CMP-182, SDS-CMP-185 — Bounded DropOldest channel with drop callback
        _records = Channel.CreateBounded<EventRecord>(
            new BoundedChannelOptions(Capacity)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            },
            OnRecordDropped);
    }

    /// <summary>
    /// Name of the served device, used in the overflow and write failure log entries.
    /// </summary>
    // SDS-CMP-188 — Device name for the log entries
    public string DeviceName
    {
        get => _deviceName;
        set => _deviceName = value;
    }

    /// <summary>
    /// Number of event records waiting in the channel.
    /// </summary>
    internal int QueuedCount => _records.Reader.Count;

    /// <summary>
    /// Writes one event record into the channel without waiting. A write into the full channel discards the oldest record.
    /// </summary>
    /// <param name="record">The mapped event record.</param>
    /// <param name="cancellationToken">Not used, the write never waits.</param>
    /// <returns>A completed task.</returns>
    // SDS-CMP-180, SDS-CMP-187 — Only entry into the event channel
    internal ValueTask EnqueueAsync(EventRecord record, CancellationToken cancellationToken)
    {
        _records.Writer.TryWrite(record);
        TryEndOverflowEpisode();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    // SDS-CMP-183 — One loop reads batches of up to MaxBatchSize records
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<EventRecord>(_maxBatchSize);
        var reader = _records.Reader;
        try
        {
            while (await reader.WaitToReadAsync(stoppingToken))
            {
                batch.Clear();
                while (batch.Count < _maxBatchSize && reader.TryRead(out var record))
                {
                    batch.Add(record);
                }

                // SDS-CMP-187 — A batch read can end the episode
                TryEndOverflowEpisode();
                await WriteUntilStoredAsync(batch, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host stops.
        }
    }

    // SDS-CMP-184, SDS-CMP-192 — Keep the batch, log, wait, write it again
    private async Task WriteUntilStoredAsync(List<EventRecord> batch, CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                await _writer.WriteAsync(batch, stoppingToken);
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                OpcUaLog.EventStoreWriteFailed(_logger, ex, DeviceName);
            }

            await Task.Delay(BrokerConnection.RetryDelay, _timeProvider, stoppingToken);
        }
    }

    // SDS-CMP-185, SDS-CMP-186 — Count drops, Warning only at episode start
    private void OnRecordDropped(EventRecord dropped)
    {
        if (Interlocked.Increment(ref _episodeDropped) == 1)
        {
            OpcUaLog.EventQueueOverflowStarted(_logger, DeviceName);
        }
    }

    // SDS-CMP-187 — Half full or less ends the episode
    private void TryEndOverflowEpisode()
    {
        if ((long)_records.Reader.Count * 2 > Capacity || Interlocked.Read(ref _episodeDropped) == 0)
        {
            return;
        }

        var dropped = Interlocked.Exchange(ref _episodeDropped, 0);
        if (dropped > 0)
        {
            OpcUaLog.EventQueueOverflowEnded(_logger, DeviceName, dropped);
        }
    }
}
