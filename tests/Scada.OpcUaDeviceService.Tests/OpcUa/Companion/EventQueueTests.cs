using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scada.EventStore;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Companion;

/// <summary>
/// The event queue of one device and its writer loop, against a fake event store writer.
/// </summary>
public sealed class EventQueueTests : IAsyncDisposable
{
    private static readonly Guid DeviceId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private readonly SignalingTimeProvider _time = new();
    private readonly FakeEventStoreWriter _writer = new();
    private readonly ListLogger<EventQueue> _log = new();
    private EventQueue? _queue;

    private EventQueue NewQueue(int maxBatchSize)
    {
        _queue = new EventQueue(_writer, Options.Create(new PublishingOptions { MaxBatchSize = maxBatchSize }), _time, _log) { DeviceName = "IMM_1" };
        return _queue;
    }

    private static EventRecord Record(int n) => new(DeviceId, EventKind.Device, n.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "nsu=urn:test;s=T", "T", new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero), 500, null, null, null, false);

    private static void Enqueue(EventQueue queue, int from, int count)
    {
        for (var n = from; n < from + count; n++)
        {
            _ = queue.EnqueueAsync(Record(n), CancellationToken.None);
        }
    }

    private static string[] Ids(EventRecord[] batch) => batch.Select(r => r.EventId).ToArray();

    public async ValueTask DisposeAsync()
    {
        if (_queue is not null)
        {
            await _queue.StopAsync(CancellationToken.None);
            _queue.Dispose();
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.12")]
    [Trait("Requirement", "FDS-CMP-05.14")]
    [Trait("Requirement", "SDS-CMP-183")]
    public async Task Records_are_written_in_queue_order_in_batches_of_MaxBatchSize()
    {
        var queue = NewQueue(maxBatchSize: 2);
        Enqueue(queue, 0, 5);

        await queue.StartAsync(CancellationToken.None);

        Assert.Equal(["0", "1"], Ids(await _writer.NextCallAsync()));
        Assert.Equal(["2", "3"], Ids(await _writer.NextCallAsync()));
        Assert.Equal(["4"], Ids(await _writer.NextCallAsync()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.14")]
    [Trait("Requirement", "FDS-CMP-05.15")]
    [Trait("Requirement", "FDS-CMP-05.19")]
    [Trait("Requirement", "SDS-CMP-184")]
    [Trait("Requirement", "SDS-CMP-192")]
    public async Task Failed_batch_is_logged_and_written_again_after_5000_ms_before_newer_records()
    {
        _writer.FailuresLeft = 1;
        var queue = NewQueue(maxBatchSize: 2);
        Enqueue(queue, 0, 2);
        await queue.StartAsync(CancellationToken.None);

        Assert.Equal(["0", "1"], Ids(await _writer.NextCallAsync()));
        Assert.Equal(TimeSpan.FromMilliseconds(5000), await _time.NextTimerAsync());
        var warning = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("IMM_1", warning.Message);
        Assert.IsType<InvalidOperationException>(warning.Exception);

        Enqueue(queue, 2, 1);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(4999));
        Assert.Single(_writer.Batches);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(["0", "1"], Ids(await _writer.NextCallAsync()));
        Assert.Equal(["2"], Ids(await _writer.NextCallAsync()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.15")]
    [Trait("Requirement", "FDS-CMP-05.19")]
    [Trait("Requirement", "SDS-CMP-184")]
    [Trait("Requirement", "SDS-CMP-192")]
    public async Task Each_failed_attempt_logs_one_warning_and_the_batch_is_kept_until_written()
    {
        _writer.FailuresLeft = 2;
        var queue = NewQueue(maxBatchSize: 10);
        Enqueue(queue, 0, 3);
        await queue.StartAsync(CancellationToken.None);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await _writer.NextCallAsync();
            await _time.NextTimerAsync();
            _time.Fake.Advance(TimeSpan.FromMilliseconds(5000));
        }

        Assert.Equal(["0", "1", "2"], Ids(await _writer.NextCallAsync()));
        Assert.Equal(2, _log.Count(LogLevel.Warning));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.16")]
    [Trait("Requirement", "FDS-CMP-05.18")]
    [Trait("Requirement", "SDS-CMP-182")]
    public async Task Full_queue_discards_the_oldest_records_and_keeps_the_newest_10000()
    {
        var queue = NewQueue(maxBatchSize: EventQueue.Capacity);
        Enqueue(queue, 0, EventQueue.Capacity + 5);

        Assert.Equal(10_000, queue.QueuedCount);
        await queue.StartAsync(CancellationToken.None);

        var batch = await _writer.NextCallAsync();
        Assert.Equal(10_000, batch.Length);
        Assert.Equal("5", batch[0].EventId);
        Assert.Equal("10004", batch[^1].EventId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.17")]
    [Trait("Requirement", "SDS-CMP-185")]
    [Trait("Requirement", "SDS-CMP-186")]
    [Trait("Requirement", "SDS-CMP-187")]
    public async Task Overflow_episode_logs_one_warning_at_start_and_one_with_the_discarded_count_at_end()
    {
        var queue = NewQueue(maxBatchSize: EventQueue.Capacity);
        Enqueue(queue, 0, EventQueue.Capacity + 3);

        var start = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Warning, start.Level);
        Assert.Contains("IMM_1", start.Message);
        Assert.Contains("full", start.Message);

        await queue.StartAsync(CancellationToken.None);
        await _writer.NextCallAsync();

        Assert.Equal(2, _log.Entries.Count);
        var end = _log.Entries.Last();
        Assert.Equal(LogLevel.Warning, end.Level);
        Assert.Contains("IMM_1", end.Message);
        Assert.Contains("3 event records", end.Message);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.17")]
    [Trait("Requirement", "SDS-CMP-187")]
    public void Episode_does_not_end_while_the_queue_is_more_than_half_full()
    {
        var queue = NewQueue(maxBatchSize: 10);
        Enqueue(queue, 0, EventQueue.Capacity + 1);
        Enqueue(queue, 0, 1);

        Assert.Single(_log.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.14")]
    [Trait("Requirement", "FDS-CMP-05.16")]
    [Trait("Requirement", "FDS-CMP-05.18")]
    [Trait("Requirement", "SDS-CMP-182")]
    [Trait("Requirement", "SDS-CMP-184")]
    public async Task Queue_filled_during_a_retry_writes_the_held_batch_first_then_the_newest_10000()
    {
        _writer.FailuresLeft = 1;
        var queue = NewQueue(maxBatchSize: 2);
        Enqueue(queue, 0, 2);
        await queue.StartAsync(CancellationToken.None);
        Assert.Equal(["0", "1"], Ids(await _writer.NextCallAsync()));
        await _time.NextTimerAsync();

        // Inside the 5000 ms retry delay: 10,005 newer records, so the 5 oldest of them are discarded.
        Enqueue(queue, 2, EventQueue.Capacity + 5);
        Assert.Equal(EventQueue.Capacity, queue.QueuedCount);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(5000));

        Assert.Equal(["0", "1"], Ids(await _writer.NextCallAsync()));
        var written = new List<string>(EventQueue.Capacity);
        while (written.Count < EventQueue.Capacity)
        {
            written.AddRange(Ids(await _writer.NextCallAsync()));
        }

        Assert.Equal(Enumerable.Range(7, EventQueue.Capacity).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)), written);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.17")]
    [Trait("Requirement", "SDS-CMP-187")]
    public async Task Episode_ends_once_when_a_read_leaves_5000_records_and_not_at_5001()
    {
        const int batch = 4999;
        var queue = NewQueue(maxBatchSize: batch);
        Enqueue(queue, 0, EventQueue.Capacity + 1);
        _writer.FailuresLeft = 1;

        // First read leaves 5,001 records; the failed write holds the loop in the retry delay.
        await queue.StartAsync(CancellationToken.None);
        await _writer.NextCallAsync();
        await _time.NextTimerAsync();
        Assert.Equal(5001, queue.QueuedCount);
        Assert.Empty(OverflowEnded());

        // 9,999 queued, so the next read leaves exactly 5,000.
        Enqueue(queue, EventQueue.Capacity + 1, 4998);
        Assert.Empty(OverflowEnded());
        _time.Fake.Advance(TimeSpan.FromMilliseconds(5000));
        await _writer.NextCallAsync();
        await _writer.NextCallAsync();

        var end = Assert.Single(OverflowEnded());
        Assert.Contains("1 event records", end.Message);

        // The remaining reads leave 1 and 0 records and log no second end.
        await _writer.NextCallAsync();
        await _writer.NextCallAsync();
        Assert.Single(OverflowEnded());
    }

    private List<(LogLevel Level, Exception? Exception, string Message)> OverflowEnded()
        => _log.Entries.Where(e => e.Message.Contains("overflow", StringComparison.Ordinal) && e.Message.Contains("ended", StringComparison.Ordinal)).ToList();
}
