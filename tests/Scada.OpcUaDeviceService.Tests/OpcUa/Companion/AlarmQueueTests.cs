using System.Reflection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scada.EventStore;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Companion;

/// <summary>
/// The alarm queue of one device and its writer loop, against fake alarm and event store writers.
/// </summary>
public sealed class AlarmQueueTests : IAsyncDisposable
{
    private static readonly Guid DeviceId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private readonly SignalingTimeProvider _time = new();
    private readonly FakeAlarmStoreWriter _writer = new();
    private readonly ListLogger<AlarmQueue> _log = new();
    private readonly List<IHostedService> _started = [];

    private AlarmQueue NewQueue(int maxBatchSize = 10)
        => new(_writer, Options.Create(new PublishingOptions { MaxBatchSize = maxBatchSize }), _time, _log) { DeviceName = "IMM_1" };

    private static AlarmRecord Record(int n) => new(DeviceId, EventKind.Device, n.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "nsu=urn:test;s=T", "T", new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero), 500, null, null, "nsu=urn:test;s=C", true);

    private static void Enqueue(AlarmQueue queue, int from, int count)
    {
        for (var n = from; n < from + count; n++)
        {
            queue.Enqueue(Record(n));
        }
    }

    private async Task StartAsync(IHostedService service)
    {
        _started.Add(service);
        await service.StartAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var service in _started)
        {
            await service.StopAsync(CancellationToken.None);
            ((IDisposable)service).Dispose();
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.7")]
    [Trait("Requirement", "FDS-CMP-06.9")]
    [Trait("Requirement", "SDS-CMP-202")]
    [Trait("Requirement", "SDS-CMP-203")]
    [Trait("Requirement", "SDS-CMP-205")]
    public async Task Records_are_written_to_the_alarm_store_writer_in_queue_order()
    {
        var queue = NewQueue(maxBatchSize: 2);
        Enqueue(queue, 0, 3);

        await StartAsync(queue);

        Assert.Equal(["0", "1"], (await _writer.NextCallAsync()).Select(r => r.EventId));
        Assert.Equal(["2"], (await _writer.NextCallAsync()).Select(r => r.EventId));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.9")]
    [Trait("Requirement", "FDS-CMP-06.13")]
    [Trait("Requirement", "SDS-CMP-202")]
    [Trait("Requirement", "SDS-CMP-207")]
    public async Task Failed_write_logs_a_warning_naming_the_device_and_retries_the_batch_after_5000_ms()
    {
        _writer.FailuresLeft = 1;
        var queue = NewQueue();
        Enqueue(queue, 0, 2);
        await StartAsync(queue);

        await _writer.NextCallAsync();
        Assert.Equal(TimeSpan.FromMilliseconds(5000), await _time.NextTimerAsync());
        var warning = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("IMM_1", warning.Message);
        Assert.Contains("alarm store", warning.Message);
        Assert.IsType<InvalidOperationException>(warning.Exception);

        _time.Fake.Advance(TimeSpan.FromMilliseconds(5000));
        Assert.Equal(["0", "1"], (await _writer.NextCallAsync()).Select(r => r.EventId));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.10")]
    [Trait("Requirement", "FDS-CMP-06.12")]
    [Trait("Requirement", "SDS-CMP-205")]
    public async Task Full_queue_discards_the_oldest_records_and_keeps_the_newest_10000()
    {
        var queue = NewQueue(maxBatchSize: AlarmQueue.Capacity);
        Enqueue(queue, 0, AlarmQueue.Capacity + 5);

        Assert.Equal(10_000, queue.QueuedCount);
        await StartAsync(queue);

        var batch = await _writer.NextCallAsync();
        Assert.Equal(10_000, batch.Length);
        Assert.Equal("5", batch[0].EventId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.11")]
    [Trait("Requirement", "SDS-CMP-206")]
    public async Task Overflow_episode_logs_one_alarm_queue_warning_at_start_and_one_with_the_count_at_end()
    {
        var queue = NewQueue(maxBatchSize: AlarmQueue.Capacity);
        Enqueue(queue, 0, AlarmQueue.Capacity + 3);

        var start = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Warning, start.Level);
        Assert.Contains("Alarm queue of device IMM_1 is full", start.Message);

        await StartAsync(queue);
        await _writer.NextCallAsync();

        Assert.Equal(2, _log.Entries.Count);
        var end = _log.Entries.Last();
        Assert.Equal(LogLevel.Warning, end.Level);
        Assert.Contains("IMM_1", end.Message);
        Assert.Contains("3 alarm change records", end.Message);
    }

    [Theory]
    [InlineData(nameof(OpcUaLog.AlarmQueueOverflowStarted), 35)]
    [InlineData(nameof(OpcUaLog.AlarmQueueOverflowEnded), 36)]
    [InlineData(nameof(OpcUaLog.AlarmStoreWriteFailed), 37)]
    [Trait("Requirement", "FDS-CMP-06.11")]
    [Trait("Requirement", "FDS-CMP-06.13")]
    [Trait("Requirement", "SDS-CMP-206")]
    [Trait("Requirement", "SDS-CMP-207")]
    public void Alarm_queue_log_entries_have_their_own_event_ids_at_warning(string method, int eventId)
    {
        var attribute = typeof(OpcUaLog).GetMethod(method)!.GetCustomAttribute<LoggerMessageAttribute>()!;

        Assert.Equal(eventId, attribute.EventId);
        Assert.Equal(LogLevel.Warning, attribute.Level);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.14")]
    [Trait("Requirement", "SDS-CMP-208")]
    public async Task Failing_alarm_writes_do_not_hold_the_event_queue()
    {
        _writer.FailuresLeft = int.MaxValue;
        var events = new FakeEventStoreWriter();
        var eventQueue = new EventQueue(events, Options.Create(new PublishingOptions { MaxBatchSize = 10 }), _time, new ListLogger<EventQueue>());
        var alarmQueue = NewQueue();
        await StartAsync(alarmQueue);
        await StartAsync(eventQueue);

        alarmQueue.Enqueue(Record(1));
        await _writer.NextCallAsync();
        await _time.NextTimerAsync();
        await eventQueue.EnqueueAsync(new EventRecord(DeviceId, EventKind.Device, "1", "nsu=urn:test;s=T", "T",
            new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero), 500, null, null, "nsu=urn:test;s=C", true), CancellationToken.None);

        Assert.Equal("1", Assert.Single(await events.NextCallAsync()).EventId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.14")]
    [Trait("Requirement", "SDS-CMP-208")]
    public async Task Failing_event_writes_do_not_hold_the_alarm_queue()
    {
        var events = new FakeEventStoreWriter { FailuresLeft = int.MaxValue };
        var eventQueue = new EventQueue(events, Options.Create(new PublishingOptions { MaxBatchSize = 10 }), _time, new ListLogger<EventQueue>());
        var alarmQueue = NewQueue();
        await StartAsync(eventQueue);
        await StartAsync(alarmQueue);

        await eventQueue.EnqueueAsync(new EventRecord(DeviceId, EventKind.Device, "1", "nsu=urn:test;s=T", "T",
            new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero), 500, null, null, "nsu=urn:test;s=C", true), CancellationToken.None);
        await events.NextCallAsync();
        await _time.NextTimerAsync();
        alarmQueue.Enqueue(Record(1));

        Assert.Equal("1", Assert.Single(await _writer.NextCallAsync()).EventId);
    }
}
