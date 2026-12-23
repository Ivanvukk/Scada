using System.Threading.Channels;
using Scada.Messaging;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// Records of the device that wait to be written into a store.
/// One loop writes them in batches and retries a failed batch until it is stored.
/// </summary>
/// <typeparam name="TRecord">Type of the queued record.</typeparam>
// SDS-CMP-202, SDS-CMP-208 — Shared bounded channel and writer loop per queue
public abstract class RecordQueue<TRecord> : BackgroundService
{
    private readonly int _capacity;
    private readonly int _maxBatchSize;
    private readonly TimeProvider _timeProvider;
    private readonly Channel<TRecord> _records;
    private volatile string _deviceName = string.Empty;
    private long _episodeDropped;

    /// <summary>
    /// Creates the queue and its bounded channel.
    /// </summary>
    /// <param name="capacity">Capacity of the channel in records.</param>
    /// <param name="maxBatchSize">Largest number of records per write.</param>
    /// <param name="timeProvider">Clock of the retry delay.</param>
    private protected RecordQueue(int capacity, int maxBatchSize, TimeProvider timeProvider)
    {
        _capacity = capacity;
        _maxBatchSize = maxBatchSize;
        _timeProvider = timeProvider;

        // SDS-CMP-182, SDS-CMP-185 — Bounded DropOldest channel with drop callback
        _records = Channel.CreateBounded<TRecord>(
            new BoundedChannelOptions(capacity)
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
    // SDS-CMP-188, SDS-CMP-209 — Device name for the log entries
    public string DeviceName
    {
        get => _deviceName;
        set => _deviceName = value;
    }

    /// <summary>
    /// Number of records waiting in the channel.
    /// </summary>
    internal int QueuedCount => _records.Reader.Count;

    /// <summary>
    /// Writes one record into the channel without waiting. A write into the full channel discards the oldest record.
    /// </summary>
    /// <param name="record">The record.</param>
    // SDS-CMP-203, SDS-CMP-187 — Only entry into the channel, never waits
    internal void Enqueue(TRecord record)
    {
        _records.Writer.TryWrite(record);
        TryEndOverflowEpisode();
    }

    /// <summary>
    /// Writes one record into the channel without waiting.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="cancellationToken">Not used, the write never waits.</param>
    /// <returns>A completed task.</returns>
    // SDS-CMP-203 — Delegate form of Enqueue
    internal ValueTask EnqueueAsync(TRecord record, CancellationToken cancellationToken)
    {
        Enqueue(record);
        return ValueTask.CompletedTask;
    }

    /// <summary>Writes one batch into the store.</summary>
    /// <param name="batch">Records in queue order.</param>
    /// <param name="cancellationToken">Stopping token of the loop.</param>
    /// <returns>A task that completes when the batch is stored.</returns>
    private protected abstract Task WriteAsync(IReadOnlyList<TRecord> batch, CancellationToken cancellationToken);

    /// <summary>Logs the start of an overflow episode.</summary>
    private protected abstract void LogOverflowStarted();

    /// <summary>Logs the end of an overflow episode.</summary>
    /// <param name="dropped">Number of records discarded during the episode.</param>
    private protected abstract void LogOverflowEnded(long dropped);

    /// <summary>Logs a failed write before the retry delay.</summary>
    /// <param name="exception">Failure of the write.</param>
    private protected abstract void LogWriteFailed(Exception exception);

    /// <inheritdoc />
    // SDS-CMP-183 — One loop reads batches of up to MaxBatchSize records
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<TRecord>(_maxBatchSize);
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

    // SDS-CMP-184, SDS-CMP-192, SDS-CMP-207 — Keep the batch, log, wait, write it again
    private async Task WriteUntilStoredAsync(List<TRecord> batch, CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                await WriteAsync(batch, stoppingToken);
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                LogWriteFailed(ex);
            }

            await Task.Delay(BrokerConnection.RetryDelay, _timeProvider, stoppingToken);
        }
    }

    // SDS-CMP-185, SDS-CMP-186 — Count drops, Warning only at episode start
    private void OnRecordDropped(TRecord dropped)
    {
        if (Interlocked.Increment(ref _episodeDropped) == 1)
        {
            LogOverflowStarted();
        }
    }

    // SDS-CMP-187 — Half full or less ends the episode
    private void TryEndOverflowEpisode()
    {
        if ((long)_records.Reader.Count * 2 > _capacity || Interlocked.Read(ref _episodeDropped) == 0)
        {
            return;
        }

        var dropped = Interlocked.Exchange(ref _episodeDropped, 0);
        if (dropped > 0)
        {
            LogOverflowEnded(dropped);
        }
    }
}
