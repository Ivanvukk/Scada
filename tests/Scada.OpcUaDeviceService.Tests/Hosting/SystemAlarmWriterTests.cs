using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Scada.EventStore;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Hosting;

/// <summary>
/// The records of the System alarm writer, read from fake store writers behind the real queues.
/// </summary>
public sealed class SystemAlarmWriterTests : IAsyncDisposable
{
    private static readonly Guid DeviceId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private readonly SignalingTimeProvider _time = new();
    private readonly FakeAlarmStoreWriter _alarmWriter = new();
    private readonly FakeEventStoreWriter _eventWriter = new();
    private readonly AlarmQueue _alarmQueue;
    private readonly EventQueue _eventQueue;
    private readonly SystemAlarmWriter _writer;

    public SystemAlarmWriterTests()
    {
        var options = Options.Create(new PublishingOptions { MaxBatchSize = 10 });
        _alarmQueue = new AlarmQueue(_alarmWriter, options, _time, NullLogger<AlarmQueue>.Instance);
        _eventQueue = new EventQueue(_eventWriter, options, _time, NullLogger<EventQueue>.Instance);
        _writer = new SystemAlarmWriter(_alarmQueue, _eventQueue, _time);
        _time.Fake.SetUtcNow(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var queue in new BackgroundService[] { _alarmQueue, _eventQueue })
        {
            await queue.StopAsync(CancellationToken.None);
            queue.Dispose();
        }
    }

    [Theory]
    [InlineData(SystemAlarmCauses.ConfigurationError, true, "Configuration error of device IMM_1")]
    [InlineData(SystemAlarmCauses.ConfigurationNotApplied, false, "Configuration change not applied on device IMM_1")]
    [Trait("Requirement", "FDS-OPC-26.1")]
    [Trait("Requirement", "FDS-OPC-26.2")]
    [Trait("Requirement", "FDS-OPC-26.7")]
    [Trait("Requirement", "FDS-OPC-26.8")]
    [Trait("Requirement", "FDS-OPC-26.9")]
    [Trait("Requirement", "FDS-OPC-26.10")]
    [Trait("Requirement", "SDS-OPC-383")]
    [Trait("Requirement", "SDS-OPC-384")]
    [Trait("Requirement", "SDS-OPC-385")]
    [Trait("Requirement", "SDS-OPC-386")]
    [Trait("Requirement", "SDS-OPC-387")]
    [Trait("Requirement", "SDS-OPC-388")]
    [Trait("Requirement", "FDS-OPC-26.12")]
    [Trait("Requirement", "SDS-OPC-396")]
    public async Task Change_writes_one_system_alarm_record_and_one_system_event_record(string cause, bool active, string message)
    {
        _writer.WriteChange(DeviceId, "IMM_1", cause, active);
        await _alarmQueue.StartAsync(CancellationToken.None);
        await _eventQueue.StartAsync(CancellationToken.None);

        var alarm = Assert.Single(await _alarmWriter.NextCallAsync());
        var record = Assert.Single(await _eventWriter.NextCallAsync());
        var now = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
        Assert.Equal(new AlarmRecord(DeviceId, EventKind.System, alarm.EventId, cause, cause, now, 700, message, null, cause, active), alarm);
        Assert.Equal(new EventRecord(DeviceId, EventKind.System, record.EventId, cause, cause, now, 700, message, null, null, true), record);
        Assert.True(Guid.TryParse(alarm.EventId, out _));
        Assert.True(Guid.TryParse(record.EventId, out _));
        Assert.NotEqual(alarm.EventId, record.EventId);
        Assert.Equal(TimeSpan.Zero, alarm.DeviceTime.Offset);
        Assert.Equal("scada:ConfigurationError", SystemAlarmCauses.ConfigurationError);
        Assert.Equal("scada:ConfigurationNotApplied", SystemAlarmCauses.ConfigurationNotApplied);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-26.11")]
    [Trait("Requirement", "SDS-OPC-393")]
    public async Task Start_writes_one_alarm_record_per_cause_with_the_given_state_and_no_event_record()
    {
        _writer.WriteStart(DeviceId, "IMM_1", misconfigured: true, outdated: false);
        await _alarmQueue.StartAsync(CancellationToken.None);

        var alarms = await _alarmWriter.NextCallAsync();
        Assert.Equal([(SystemAlarmCauses.ConfigurationError, true), (SystemAlarmCauses.ConfigurationNotApplied, false)],
            alarms.Select(a => (a.ConditionId, a.Active)));
        Assert.Equal(0, _eventQueue.QueuedCount);
    }
}
