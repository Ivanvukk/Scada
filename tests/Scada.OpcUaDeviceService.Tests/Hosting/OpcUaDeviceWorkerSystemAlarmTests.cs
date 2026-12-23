using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Scada.Domain.Devices;
using Scada.EventStore;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Hosting;

/// <summary>
/// System alarms written by the worker through the alarm and event queues, against fake store writers.
/// </summary>
public sealed class OpcUaDeviceWorkerSystemAlarmTests : IAsyncDisposable
{
    private static readonly TimeSpan FiveSeconds = TimeSpan.FromMilliseconds(5000);

    private readonly SignalingTimeProvider _time = new();
    private readonly FakeTagValuePublisher _publisher = new();
    private readonly FakeDeviceConfigurationProvider _config = new();
    private readonly FakeDeviceStatePublisher _states = new();
    private readonly FakeAlarmStoreWriter _alarmWriter = new();
    private readonly FakeEventStoreWriter _eventWriter = new();
    private readonly Channel<DeviceCommand> _commands = Channel.CreateUnbounded<DeviceCommand>();
    private readonly TagValuePipeline _pipeline;
    private readonly AlarmQueue _alarmQueue;
    private readonly EventQueue _eventQueue;
    private OpcUaDeviceWorker? _worker;

    public OpcUaDeviceWorkerSystemAlarmTests()
    {
        var options = Options.Create(new PublishingOptions());
        _pipeline = new TagValuePipeline(_publisher, new DeadbandFilter(), _time, options, FakeMeterFactory.Metrics(), NullLogger<TagValuePipeline>.Instance);
        _alarmQueue = new AlarmQueue(_alarmWriter, options, _time, NullLogger<AlarmQueue>.Instance);
        _eventQueue = new EventQueue(_eventWriter, options, _time, NullLogger<EventQueue>.Instance);
        _publisher.RaiseBrokerAvailable();
    }

    private OpcUaDeviceWorker Worker => _worker!;

    private AlarmRecord[] Alarms
    {
        get
        {
            lock (_alarmWriter.Batches)
            {
                return _alarmWriter.Batches.SelectMany(b => b).ToArray();
            }
        }
    }

    private EventRecord[] Events
    {
        get
        {
            lock (_eventWriter.Batches)
            {
                return _eventWriter.Batches.SelectMany(b => b).ToArray();
            }
        }
    }

    private async Task StartAsync()
    {
        await _pipeline.StartAsync(CancellationToken.None);
        await _alarmQueue.StartAsync(CancellationToken.None);
        await _eventQueue.StartAsync(CancellationToken.None);
        _worker = new OpcUaDeviceWorker(_config, new OpcUaUserIdentityFactory(new FakeCredentialProvider()), _pipeline, _states,
            () => new FakeOpcUaConnection(), _commands, _time, new ListLogger<OpcUaDeviceWorker>(),
            eventQueue: _eventQueue, alarmQueue: _alarmQueue, systemAlarmWriter: new SystemAlarmWriter(_alarmQueue, _eventQueue, _time));
        await _worker.StartAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        if (_worker is not null)
        {
            await _worker.StopAsync(CancellationToken.None);
            _worker.Dispose();
        }

        foreach (var service in new BackgroundService[] { _eventQueue, _alarmQueue, _pipeline })
        {
            await service.StopAsync(CancellationToken.None);
            service.Dispose();
        }
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10))
            {
                Assert.Fail("Condition not reached within 10 s.");
            }

            await Task.Delay(2);
        }
    }

    private static void AssertSystemRecord(EventKind kind, string eventId, DateTimeOffset deviceTime, short severity, string? sourceName)
    {
        Assert.Equal(EventKind.System, kind);
        Assert.True(Guid.TryParse(eventId, out _));
        Assert.Equal(TimeSpan.Zero, deviceTime.Offset);
        Assert.Equal(700, severity);
        Assert.Null(sourceName);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-26.11")]
    [Trait("Requirement", "FDS-OPC-26.9")]
    [Trait("Requirement", "SDS-OPC-393")]
    [Trait("Requirement", "SDS-OPC-394")]
    public async Task First_load_writes_both_system_alarms_inactive_as_alarm_records_without_event_records()
    {
        await StartAsync();
        await Eventually(() => Worker.State == DeviceState.Connected && Alarms.Length == 2);

        var alarms = Alarms;
        Assert.Equal([SystemAlarmCauses.ConfigurationError, SystemAlarmCauses.ConfigurationNotApplied], alarms.Select(a => a.ConditionId));
        Assert.All(alarms, a => Assert.False(a.Active));
        Assert.All(alarms, a => AssertSystemRecord(a.Kind, a.EventId, a.DeviceTime, a.Severity, a.SourceName));
        Assert.Empty(Events);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.11")]
    [Trait("Requirement", "FDS-CMP-06.13")]
    [Trait("Requirement", "SDS-CMP-209")]
    public async Task Alarm_queue_takes_the_device_name_of_the_loaded_configuration()
    {
        await StartAsync();
        await Eventually(() => Worker.State == DeviceState.Connected);

        Assert.Equal("PLC_1", _alarmQueue.DeviceName);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-26.1")]
    [Trait("Requirement", "FDS-OPC-26.2")]
    [Trait("Requirement", "FDS-OPC-26.3")]
    [Trait("Requirement", "FDS-OPC-26.4")]
    [Trait("Requirement", "FDS-OPC-26.10")]
    [Trait("Requirement", "FDS-OPC-26.11")]
    [Trait("Requirement", "SDS-OPC-389")]
    [Trait("Requirement", "SDS-OPC-390")]
    [Trait("Requirement", "SDS-OPC-394")]
    public async Task Entering_and_leaving_misconfigured_writes_one_alarm_record_and_one_event_record_each()
    {
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(endpointUrl: "not-a-url"), []);
        await StartAsync();
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        await Eventually(() => Alarms.Length == 3 && Events.Length == 1);

        var errorAlarms = Alarms.Where(a => a.ConditionId == SystemAlarmCauses.ConfigurationError).ToArray();
        Assert.Equal([false, true], errorAlarms.Select(a => a.Active));
        var entered = Assert.Single(Events);
        Assert.Equal(SystemAlarmCauses.ConfigurationError, entered.EventType);
        Assert.Equal("Configuration error of device PLC_1", entered.Message);

        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        _time.Fake.Advance(FiveSeconds);
        await Eventually(() => Worker.State == DeviceState.Connected && Alarms.Length == 4 && Events.Length == 2);

        var cleared = Alarms[^1];
        Assert.Equal(SystemAlarmCauses.ConfigurationError, cleared.ConditionId);
        Assert.False(cleared.Active);
        Assert.Equal(SystemAlarmCauses.ConfigurationError, Events[^1].EventType);
        Assert.Single(Alarms, a => a.Active);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-26.5")]
    [Trait("Requirement", "FDS-OPC-26.6")]
    [Trait("Requirement", "FDS-OPC-26.7")]
    [Trait("Requirement", "FDS-OPC-26.8")]
    [Trait("Requirement", "FDS-OPC-26.10")]
    [Trait("Requirement", "SDS-OPC-391")]
    [Trait("Requirement", "SDS-OPC-392")]
    public async Task Configuration_outdated_start_and_end_each_write_one_alarm_record_and_one_event_record_only_when_the_flag_changes()
    {
        await StartAsync();
        await Eventually(() => Worker.State == DeviceState.Connected && Alarms.Length == 2);

        _config.Failure = new HttpRequestException("ManagementService unreachable");
        Assert.True(_commands.Writer.TryWrite(DeviceCommand.DeviceConfig));
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        _time.Fake.Advance(FiveSeconds);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        await Eventually(() => Alarms.Length == 3 && Events.Length == 1);

        var started = Alarms[^1];
        Assert.Equal(SystemAlarmCauses.ConfigurationNotApplied, started.ConditionId);
        Assert.True(started.Active);
        var startEvent = Assert.Single(Events);
        Assert.Equal(SystemAlarmCauses.ConfigurationNotApplied, startEvent.EventType);
        Assert.Equal(SystemAlarmCauses.ConfigurationNotApplied, startEvent.EventTypeName);
        Assert.Equal("Configuration change not applied on device PLC_1", startEvent.Message);
        Assert.Null(startEvent.ConditionId);
        AssertSystemRecord(startEvent.Kind, startEvent.EventId, startEvent.DeviceTime, startEvent.Severity, startEvent.SourceName);

        _config.Failure = null;
        _time.Fake.Advance(FiveSeconds);
        await Eventually(() => !_states.ConfigurationOutdated && Alarms.Length == 4 && Events.Length == 2);

        Assert.Equal(SystemAlarmCauses.ConfigurationNotApplied, Alarms[^1].ConditionId);
        Assert.False(Alarms[^1].Active);
        Assert.Equal(SystemAlarmCauses.ConfigurationNotApplied, Events[^1].EventType);
        Assert.Equal(4, Alarms.Length);
    }
}
