using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Hosting;

public sealed class OpcUaDeviceWorkerTests : IAsyncDisposable
{
    private static readonly TimeSpan FiveSeconds = TimeSpan.FromMilliseconds(5000);

    private readonly SignalingTimeProvider _time = new();
    private readonly FakeTagValuePublisher _publisher = new();
    private readonly FakeDeviceConfigurationProvider _config = new();
    private readonly ListLogger<OpcUaDeviceWorker> _log = new();
    private readonly FakeDeviceStatePublisher _states = new();
    private readonly Channel<DeviceCommand> _commands = Channel.CreateUnbounded<DeviceCommand>();
    private readonly ConcurrentQueue<FakeOpcUaConnection> _connections = new();
    private readonly TagValuePipeline _pipeline;
    private readonly EventQueue _eventQueue;
    private OpcUaDeviceWorker? _worker;

    public OpcUaDeviceWorkerTests()
    {
        _pipeline = new TagValuePipeline(_publisher, new DeadbandFilter(), _time, Options.Create(new PublishingOptions()),
            FakeMeterFactory.Metrics(), NullLogger<TagValuePipeline>.Instance);
        _eventQueue = new EventQueue(new FakeEventStoreWriter(), Options.Create(new PublishingOptions()), _time, NullLogger<EventQueue>.Instance);
        _publisher.RaiseBrokerAvailable();
    }

    /// <summary>Creates the next connection. Defaults to one that connects at once.</summary>
    private Func<FakeOpcUaConnection> NextConnection { get; set; } = () => new FakeOpcUaConnection();

    private OpcUaDeviceWorker Worker => _worker!;

    private FakeOpcUaConnection LastConnection => _connections.Last();

    private async Task<OpcUaDeviceWorker> StartAsync()
    {
        await _pipeline.StartAsync(CancellationToken.None);
        _worker = new OpcUaDeviceWorker(_config, new OpcUaUserIdentityFactory(new FakeCredentialProvider()), _pipeline, _states,
            () =>
            {
                var connection = NextConnection();
                _connections.Enqueue(connection);
                return connection;
            },
            _commands, _time, _log, eventQueue: _eventQueue);
        await _worker.StartAsync(CancellationToken.None);
        return _worker;
    }

    public async ValueTask DisposeAsync()
    {
        if (_worker is not null)
        {
            await _worker.StopAsync(CancellationToken.None);
            _worker.Dispose();
        }

        await _pipeline.StopAsync(CancellationToken.None);
        _pipeline.Dispose();
    }

    private void Send(DeviceCommand command) => Assert.True(_commands.Writer.TryWrite(command));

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

    private Task EventuallyState(DeviceState state) => Eventually(() => Worker.State == state);

    private void AssertAlive() => Assert.False(Worker.ExecuteTask!.IsCompleted);

    private bool BadPublishedFor(Tag tag)
        => _publisher.PriorityBatches.Any(b => b.Any(m => m.TagId == tag.Id && m.Quality == Quality.Bad && m.Value is null));

    private static Device InvalidDevice() => FakeDeviceConfigurationProvider.ValidDevice(endpointUrl: "not-a-url");

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.8")]
    [Trait("Requirement", "SDS-OPC-202")]
    [Trait("Requirement", "SDS-OPC-225")]
    public void Misconfigured_is_appended_after_faulted_so_existing_values_keep_their_numbers()
    {
        Assert.Equal(4, (int)DeviceState.Faulted);
        Assert.Equal(5, (int)DeviceState.Misconfigured);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.24")]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "SDS-OPC-318")]
    public void Device_state_has_no_reconnecting_and_keeps_its_wire_numbers()
    {
        Assert.Equal([0, 1, 2, 4, 5], Enum.GetValues<DeviceState>().Select(s => (int)s));
        Assert.Equal(["Stopped", "Connecting", "Connected", "Faulted", "Misconfigured"], Enum.GetNames<DeviceState>());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.1")]
    [Trait("Requirement", "SDS-OPC-123")]
    public void State_is_stopped_before_the_worker_runs()
    {
        var worker = new OpcUaDeviceWorker(_config, new OpcUaUserIdentityFactory(new FakeCredentialProvider()), _pipeline, _states,
            () => new FakeOpcUaConnection(), _commands, _time, _log);

        Assert.Equal(DeviceState.Stopped, worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.5")]
    [Trait("Requirement", "FDS-OPC-17.2")]
    [Trait("Requirement", "FDS-OPC-17.3")]
    [Trait("Requirement", "SDS-OPC-01")]
    [Trait("Requirement", "SDS-OPC-07")]
    [Trait("Requirement", "SDS-OPC-233")]
    public async Task Enabled_device_loads_its_configuration_and_connects_with_only_active_tags()
    {
        var input = FakeDeviceConfigurationProvider.ActiveTag();
        var output = FakeDeviceConfigurationProvider.ActiveTag();
        output.TagType = TagType.Output;
        var disabled = FakeDeviceConfigurationProvider.ActiveTag();
        disabled.IsEnabled = false;
        var memory = FakeDeviceConfigurationProvider.ActiveTag();
        memory.TagType = TagType.Calculated;
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), [input, output, disabled, memory]);

        await StartAsync();
        await EventuallyState(DeviceState.Connected);

        Assert.Equal(1, _config.LoadCount);
        Assert.Equal([input.Id, output.Id], LastConnection.ConnectedTags!.Select(t => t.Id));
        Assert.Equal("PLC_1", _pipeline.DeviceName);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.17")]
    [Trait("Requirement", "SDS-CMP-194")]
    [Trait("Requirement", "SDS-CMP-188")]
    public async Task Configuration_load_sets_the_device_name_of_the_event_queue()
    {
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), [FakeDeviceConfigurationProvider.ActiveTag()]);

        await StartAsync();
        await EventuallyState(DeviceState.Connected);

        Assert.Equal("PLC_1", _eventQueue.DeviceName);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.4")]
    [Trait("Requirement", "FDS-OPC-05.1")]
    [Trait("Requirement", "FDS-OPC-19.3")]
    [Trait("Requirement", "SDS-OPC-06")]
    [Trait("Requirement", "SDS-OPC-281")]
    [Trait("Requirement", "SDS-OPC-135")]
    public async Task Disabled_device_stays_alive_without_connecting_and_connects_after_a_device_config_change()
    {
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(enabled: false), []);

        await StartAsync();
        await Eventually(() => _config.LoadCount == 1);
        AssertAlive();
        Assert.Empty(_connections);
        Assert.Equal(DeviceState.Stopped, Worker.State);

        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        Send(DeviceCommand.DeviceConfig);

        await EventuallyState(DeviceState.Connected);
        Assert.Single(_connections);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.1")]
    [Trait("Requirement", "FDS-OPC-05.10")]
    [Trait("Requirement", "FDS-OPC-17.15")]
    [Trait("Requirement", "SDS-OPC-290")]
    [Trait("Requirement", "SDS-OPC-281")]
    [Trait("Requirement", "FDS-OPC-18.1")]
    [Trait("Requirement", "SDS-OPC-263")]
    [Trait("Requirement", "SDS-OPC-129")]
    [Trait("Requirement", "SDS-OPC-130")]
    [Trait("Requirement", "SDS-OPC-355")]
    public async Task Device_config_change_closes_the_session_and_reconnects_without_delay()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var first = LastConnection;

        Send(DeviceCommand.DeviceConfig);

        await Eventually(() => _connections.Count == 2 && Worker.State == DeviceState.Connected);
        Assert.Equal(1, first.CloseCount);
        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(2, _config.LoadCount);
        Assert.Contains(_log.Entries, e => e.Message.Contains("Connected -> Stopped"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-32")]
    [Trait("Requirement", "SDS-OPC-378")]
    public async Task Tag_config_change_applies_the_new_active_tags_without_reconnecting()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var added = FakeDeviceConfigurationProvider.ActiveTag();
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), [added]);

        Send(DeviceCommand.TagConfig);

        await Eventually(() => !LastConnection.AppliedTags.IsEmpty);
        Assert.Equal([added.Id], LastConnection.AppliedTags.Single().Select(t => t.Id));
        Assert.Single(_connections);
        Assert.Equal(0, LastConnection.CloseCount);
        Assert.Equal(DeviceState.Connected, Worker.State);

        // The applied tags are the active tags that the next Bad publication covers.
        Send(DeviceCommand.Stop);
        await EventuallyState(DeviceState.Stopped);
        await Eventually(() => BadPublishedFor(added));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-02.5")]
    [Trait("Requirement", "FDS-OPC-17.8")]
    [Trait("Requirement", "FDS-OPC-17.12")]
    [Trait("Requirement", "FDS-OPC-17.18")]
    [Trait("Requirement", "FDS-OPC-19.3")]
    [Trait("Requirement", "SDS-OPC-14")]
    [Trait("Requirement", "SDS-OPC-203")]
    [Trait("Requirement", "SDS-OPC-207")]
    [Trait("Requirement", "SDS-OPC-208")]
    [Trait("Requirement", "SDS-OPC-209")]
    [Trait("Requirement", "SDS-OPC-214")]
    [Trait("Requirement", "SDS-OPC-354")]
    public async Task Invalid_settings_enter_misconfigured_and_a_valid_config_starts_connecting()
    {
        _config.Configuration = new DeviceConfiguration(InvalidDevice(), []);

        await StartAsync();
        await EventuallyState(DeviceState.Misconfigured);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("PLC_1") && e.Message.Contains("EndpointUrl"));

        Send(DeviceCommand.Start);
        await _time.NextTimerAsync();
        await _time.NextTimerAsync();
        Assert.Empty(_connections);
        Assert.Equal(DeviceState.Misconfigured, Worker.State);

        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        Send(DeviceCommand.DeviceConfig);

        await EventuallyState(DeviceState.Connected);
        Assert.Contains(_log.Entries, e => e.Message.Contains("Misconfigured -> Connecting"));
        AssertAlive();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.21")]
    [Trait("Requirement", "FDS-OPC-19.2")]
    [Trait("Requirement", "SDS-OPC-134")]
    [Trait("Requirement", "SDS-OPC-184")]
    [Trait("Requirement", "SDS-OPC-208")]
    [Trait("Requirement", "SDS-OPC-354")]
    public async Task Misconfigured_device_reloads_its_configuration_after_the_retry_delay()
    {
        _config.Configuration = new DeviceConfiguration(InvalidDevice(), []);

        await StartAsync();
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        _time.Fake.Advance(FiveSeconds);

        await EventuallyState(DeviceState.Connected);
        Assert.Equal(2, _config.LoadCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.3")]
    [Trait("Requirement", "FDS-OPC-17.9")]
    [Trait("Requirement", "SDS-OPC-05")]
    [Trait("Requirement", "SDS-OPC-204")]
    public async Task Device_of_another_type_is_misconfigured_and_never_connects()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.DeviceType = DeviceType.Modbus;
        _config.Configuration = new DeviceConfiguration(device, []);

        await StartAsync();

        await EventuallyState(DeviceState.Misconfigured);
        Assert.Empty(_connections);
        AssertAlive();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.5")]
    [Trait("Requirement", "FDS-OPC-17.10")]
    [Trait("Requirement", "SDS-OPC-205")]
    [Trait("Requirement", "SDS-OPC-206")]
    [Trait("Requirement", "SDS-OPC-357")]
    public async Task Missing_credential_is_misconfigured_and_never_connects()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Authentication = DeviceAuthentication.UserName;
        device.CredentialId = Guid.NewGuid();
        _config.Configuration = new DeviceConfiguration(device, []);

        await StartAsync();

        await EventuallyState(DeviceState.Misconfigured);
        Assert.Empty(_connections);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("PLC_1"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.7")]
    [Trait("Requirement", "FDS-OPC-17.21")]
    [Trait("Requirement", "SDS-OPC-257")]
    [Trait("Requirement", "SDS-OPC-208")]
    public async Task Missing_credential_is_read_again_after_one_reconnect_period()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Authentication = DeviceAuthentication.UserName;
        device.CredentialId = Guid.NewGuid();
        device.ReconnectPeriod = 7000;
        _config.Configuration = new DeviceConfiguration(device, []);

        await StartAsync();

        await EventuallyState(DeviceState.Misconfigured);
        Assert.Equal(TimeSpan.FromMilliseconds(7000), await _time.NextTimerAsync());
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(7000));

        await EventuallyState(DeviceState.Connected);
        Assert.Equal(2, _config.LoadCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-02.11")]
    [Trait("Requirement", "SDS-OPC-256")]
    public async Task Invalid_tag_leaves_the_device_valid_and_connecting()
    {
        var zeroScanRate = FakeDeviceConfigurationProvider.ActiveTag();
        zeroScanRate.ScanRate = 0;
        var negativeDeadband = FakeDeviceConfigurationProvider.ActiveTag();
        negativeDeadband.Deadband = -1;
        var valid = FakeDeviceConfigurationProvider.ActiveTag();
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), [zeroScanRate, negativeDeadband, valid]);

        await StartAsync();

        await EventuallyState(DeviceState.Connected);
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("invalid configuration"));
        Assert.Equal([zeroScanRate.Id, negativeDeadband.Id, valid.Id], LastConnection.ConnectedTags!.Select(t => t.Id));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.10")]
    [Trait("Requirement", "SDS-OPC-206")]
    [Trait("Requirement", "SDS-OPC-357")]
    public async Task Credential_exception_from_connecting_is_misconfigured_not_faulted()
    {
        NextConnection = () => new FakeOpcUaConnection { ConnectFailure = new CredentialException("PLC_1", "Password") };

        await StartAsync();

        await EventuallyState(DeviceState.Misconfigured);
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("-> Faulted"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-09.4")]
    [Trait("Requirement", "FDS-OPC-09.5")]
    [Trait("Requirement", "FDS-OPC-17.25")]
    [Trait("Requirement", "FDS-OPC-20.9")]
    [Trait("Requirement", "SDS-OPC-63")]
    [Trait("Requirement", "SDS-OPC-64")]
    [Trait("Requirement", "SDS-OPC-313")]
    [Trait("Requirement", "SDS-OPC-314")]
    public async Task Rejected_user_identity_is_faulted_and_logs_the_server_status_code()
    {
        NextConnection = () => new FakeOpcUaConnection { ConnectFailure = new ServiceResultException(StatusCodes.BadIdentityTokenRejected) };

        await StartAsync();

        await EventuallyState(DeviceState.Faulted);
        await Eventually(() => _log.Properties.Any(p => p.Any(kv => kv.Key == "StatusCode")));
        var statusCode = _log.Properties.SelectMany(p => p).First(kv => kv.Key == "StatusCode").Value;
        Assert.Contains(nameof(StatusCodes.BadIdentityTokenRejected), Convert.ToString(statusCode, CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("BadIdentityTokenRejected"));
    }

    public static TheoryData<Exception> UnreadableCertificateFailures() => new()
    {
        new FileNotFoundException("User certificate file not found.", "user.pfx"),
        new CryptographicException("The specified network password is not correct.")
    };

    [Theory]
    [MemberData(nameof(UnreadableCertificateFailures))]
    [Trait("Requirement", "FDS-OPC-09.6")]
    [Trait("Requirement", "FDS-OPC-09.7")]
    [Trait("Requirement", "FDS-OPC-17.25")]
    [Trait("Requirement", "SDS-OPC-65")]
    [Trait("Requirement", "SDS-OPC-313")]
    public async Task Unreadable_user_certificate_is_faulted(Exception failure)
    {
        NextConnection = () => new FakeOpcUaConnection { ConnectFailure = failure };

        await StartAsync();

        await EventuallyState(DeviceState.Faulted);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error && ReferenceEquals(e.Exception, failure));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.23")]
    [Trait("Requirement", "FDS-OPC-19.1")]
    [Trait("Requirement", "FDS-OPC-19.3")]
    [Trait("Requirement", "SDS-OPC-133")]
    [Trait("Requirement", "SDS-OPC-135")]
    [Trait("Requirement", "SDS-OPC-184")]
    [Trait("Requirement", "SDS-OPC-291")]
    [Trait("Requirement", "SDS-OPC-354")]
    public async Task Load_failure_without_a_loaded_configuration_enters_faulted_and_retries_after_5000_ms()
    {
        _config.Failure = new HttpRequestException("ManagementService unreachable");

        await StartAsync();
        await EventuallyState(DeviceState.Faulted);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());

        _config.Failure = null;
        _time.Fake.Advance(FiveSeconds - TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, _config.LoadCount);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(1));

        await EventuallyState(DeviceState.Connected);
        Assert.Equal(2, _config.LoadCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.5")]
    [Trait("Requirement", "FDS-OPC-17.25")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-41")]
    [Trait("Requirement", "SDS-OPC-161")]
    [Trait("Requirement", "SDS-OPC-313")]
    public async Task Failed_connection_attempt_stays_connecting_publishes_no_bad_and_retries_after_the_reconnect_period()
    {
        var tag = FakeDeviceConfigurationProvider.ActiveTag();
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), [tag]);
        NextConnection = () => new FakeOpcUaConnection { ConnectFailure = new InvalidOperationException("server unreachable") };

        await StartAsync();
        await Eventually(() => _connections.Count == 1 && LastConnection.DisposeCount == 1);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.Equal(DeviceState.Connecting, Worker.State);
        Assert.False(BadPublishedFor(tag));

        // Every failed attempt is followed by the next one, without a limit.
        for (var attempt = 2; attempt <= 4; attempt++)
        {
            _time.Fake.Advance(FiveSeconds);
            await Eventually(() => _connections.Count == attempt && LastConnection.DisposeCount == 1);
            Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        }

        NextConnection = () => new FakeOpcUaConnection();
        _time.Fake.Advance(FiveSeconds);

        await EventuallyState(DeviceState.Connected);
        Assert.Equal(5, _connections.Count);
        Assert.Equal(1, _config.LoadCount);
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("-> Faulted"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.9")]
    [Trait("Requirement", "SDS-OPC-314")]
    public async Task Failed_attempt_logs_the_device_the_server_status_code_and_the_server_message()
    {
        NextConnection = () => new FakeOpcUaConnection
        {
            ConnectFailure = new ServiceResultException(new ServiceResult(StatusCodes.BadTooManySessions, new LocalizedText("Server is full")))
        };

        await StartAsync();

        await Eventually(() => _log.Entries.Any(e => e.Level == LogLevel.Error && e.Message.Contains("BadTooManySessions")));
        var entry = _log.Entries.First(e => e.Level == LogLevel.Error && e.Message.Contains("BadTooManySessions"));
        Assert.Contains("PLC_1", entry.Message);
        Assert.Contains("Server is full", entry.Message);
        Assert.Equal(DeviceState.Connecting, Worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.10")]
    [Trait("Requirement", "SDS-OPC-315")]
    public async Task Failed_attempt_without_a_server_status_logs_the_network_error_message()
    {
        const string networkText = "Connection refused";
        var inner = new ServiceResult(StatusCodes.BadTcpInternalError, new LocalizedText(networkText));
        var network = new ServiceResultException(new ServiceResult(null!, StatusCodes.BadNotConnected, new LocalizedText("Not connected"), null!, inner));
        NextConnection = () => new FakeOpcUaConnection { ConnectFailure = new InvalidOperationException("connect failed", network) };

        await StartAsync();

        await Eventually(() => _log.Properties.Any(p => p.Any(kv => kv.Key == "ErrorMessage" && Equals(kv.Value, networkText))));
        var properties = _log.Properties.First(p => p.Any(kv => kv.Key == "ErrorMessage" && Equals(kv.Value, networkText)));
        Assert.Contains(properties, kv => kv.Key == "DeviceName" && Equals(kv.Value, "PLC_1"));
        Assert.Contains(properties, kv => kv.Key == "StatusCode" && kv.Value is null);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.10")]
    [Trait("Requirement", "SDS-OPC-315")]
    public void Inner_service_result_without_text_gives_its_additional_info()
    {
        var inner = new ServiceResult(null!, StatusCodes.BadTcpInternalError, LocalizedText.Null, "No route to host", (ServiceResult)null!);
        var exception = new InvalidOperationException("connect failed", new ServiceResultException(new ServiceResult(null!, StatusCodes.BadNotConnected, LocalizedText.Null, null!, inner)));

        Assert.Equal("No route to host", OpcUaDeviceWorker.InnerServiceResultMessage(exception));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.4")]
    [Trait("Requirement", "FDS-OPC-17.24")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-41")]
    [Trait("Requirement", "SDS-OPC-42")]
    [Trait("Requirement", "SDS-OPC-161")]
    [Trait("Requirement", "SDS-OPC-311")]
    [Trait("Requirement", "SDS-OPC-312")]
    public async Task Lost_connection_enters_connecting_publishes_bad_and_a_new_attempt_starts_after_the_reconnect_period()
    {
        var tag = _config.Configuration.Tags[0];
        await StartAsync();
        await EventuallyState(DeviceState.Connected);

        LastConnection.Disconnect();

        await EventuallyState(DeviceState.Connecting);
        await Eventually(() => BadPublishedFor(tag));
        await Eventually(() => LastConnection.DisposeCount == 1);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.Equal(DeviceState.Connecting, Worker.State);
        _time.Fake.Advance(FiveSeconds);

        await Eventually(() => _connections.Count == 2 && Worker.State == DeviceState.Connected);
        Assert.Contains(_log.Entries, e => e.Message.Contains("Connected -> Connecting"));
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("-> Stopped") || e.Message.Contains("-> Faulted"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.26")]
    [Trait("Requirement", "SDS-OPC-172")]
    [Trait("Requirement", "SDS-OPC-312")]
    public async Task Late_sdk_state_events_after_the_connection_ended_do_not_overwrite_connecting()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var connection = LastConnection;
        connection.LastServerContact = new DateTime(2026, 12, 14, 7, 59, 57, DateTimeKind.Utc);
        // Fires while the worker reads the contact time for its Connecting Bad timestamp.
        connection.OnContactRead = () =>
        {
            connection.OnContactRead = null;
            connection.RaiseState(DeviceState.Connected);
        };

        var entriesBeforeLoss = _log.Entries.Count;
        connection.FallSilent();
        await EventuallyState(DeviceState.Connecting);
        connection.RaiseState(DeviceState.Connected);

        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.Equal(DeviceState.Connecting, Worker.State);
        Assert.Null(connection.OnContactRead);
        Assert.DoesNotContain(_log.Entries.Skip(entriesBeforeLoss), e => e.Message.Contains("Connecting -> Connected"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "SDS-OPC-36")]
    [Trait("Requirement", "SDS-OPC-285")]
    public async Task Stop_command_in_the_retry_wait_after_a_failed_attempt_enters_stopped_and_starts_no_attempt()
    {
        NextConnection = () => new FakeOpcUaConnection { ConnectFailure = new InvalidOperationException("server unreachable") };
        await StartAsync();
        await Eventually(() => _connections.Count == 1 && LastConnection.DisposeCount == 1);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());

        Send(DeviceCommand.Stop);

        await EventuallyState(DeviceState.Stopped);
        _time.Fake.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(_connections);
        Assert.Equal(DeviceState.Stopped, Worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "SDS-OPC-285")]
    [Trait("Requirement", "SDS-OPC-354")]
    public async Task Stop_command_in_the_retry_wait_after_a_failed_load_enters_stopped()
    {
        _config.Failure = new HttpRequestException("ManagementService unreachable");
        await StartAsync();
        await EventuallyState(DeviceState.Faulted);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());

        Send(DeviceCommand.Stop);

        await EventuallyState(DeviceState.Stopped);
        _config.Failure = null;
        _time.Fake.Advance(FiveSeconds);
        await Eventually(() => _config.LoadCount == 2);
        Assert.Empty(_connections);
        Assert.Equal(DeviceState.Stopped, Worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-05.5")]
    [Trait("Requirement", "FDS-OPC-05.8")]
    [Trait("Requirement", "FDS-OPC-23.2")]
    [Trait("Requirement", "FDS-OPC-17.14")]
    [Trait("Requirement", "SDS-OPC-263")]
    [Trait("Requirement", "SDS-OPC-34")]
    [Trait("Requirement", "SDS-OPC-35")]
    [Trait("Requirement", "SDS-OPC-36")]
    [Trait("Requirement", "SDS-OPC-163")]
    public async Task Stop_command_publishes_bad_then_closes_and_no_attempt_starts_until_a_start_command()
    {
        var tag = _config.Configuration.Tags[0];
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var badBeforeClose = false;
        LastConnection.OnClose = () => badBeforeClose = BadPublishedFor(tag);

        Send(DeviceCommand.Stop);

        await EventuallyState(DeviceState.Stopped);
        Assert.True(badBeforeClose);
        Assert.Equal(1, LastConnection.CloseCount);

        Send(DeviceCommand.DeviceConfig);
        await Eventually(() => _config.LoadCount == 2);
        _time.Fake.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(_connections);

        Send(DeviceCommand.Start);
        await Eventually(() => _connections.Count == 2 && Worker.State == DeviceState.Connected);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-23.2")]
    [Trait("Requirement", "SDS-OPC-163")]
    [Trait("Requirement", "SDS-OPC-251")]
    public async Task Stop_command_closes_the_session_1000_ms_after_an_unconfirmed_bad_publication()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        _publisher.Gate = _ => new TaskCompletionSource().Task;

        Send(DeviceCommand.Stop);

        Assert.Equal(TimeSpan.FromMilliseconds(1000), await _time.NextTimerAsync());
        _time.Fake.Advance(TimeSpan.FromMilliseconds(999));
        Assert.Equal(0, LastConnection.CloseCount);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(1));

        await Eventually(() => LastConnection.CloseCount == 1);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.7")]
    [Trait("Requirement", "FDS-OPC-19.4")]
    [Trait("Requirement", "FDS-OPC-19.5")]
    [Trait("Requirement", "SDS-OPC-310")]
    public async Task Session_close_that_does_not_answer_is_cancelled_after_1000_ms()
    {
        NextConnection = () => new FakeOpcUaConnection { CloseGate = new TaskCompletionSource().Task };
        await StartAsync();
        await EventuallyState(DeviceState.Connected);

        Send(DeviceCommand.Stop);

        await Eventually(() => LastConnection.CloseStarted);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(999));
        Assert.False(LastConnection.CloseCancelled);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(1));

        await Eventually(() => LastConnection.CloseCancelled && Worker.State == DeviceState.Stopped);
        AssertAlive();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.6")]
    [Trait("Requirement", "FDS-OPC-05.7")]
    [Trait("Requirement", "SDS-OPC-200")]
    [Trait("Requirement", "SDS-OPC-201")]
    public async Task Start_command_for_a_disabled_device_is_ignored_with_a_warning()
    {
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(enabled: false), []);

        await StartAsync();
        await Eventually(() => _config.LoadCount == 1);
        Send(DeviceCommand.Start);

        await Eventually(() => _log.Entries.Any(e => e.Level == LogLevel.Warning && e.Message.Contains("PLC_1")));
        Assert.Empty(_connections);
        AssertAlive();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.4")]
    [Trait("Requirement", "FDS-OPC-17.20")]
    [Trait("Requirement", "SDS-OPC-210")]
    public async Task Valid_config_of_a_disabled_device_leaves_misconfigured_to_stopped()
    {
        _config.Configuration = new DeviceConfiguration(InvalidDevice(), []);
        await StartAsync();
        await EventuallyState(DeviceState.Misconfigured);

        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(enabled: false), []);
        Send(DeviceCommand.DeviceConfig);

        await EventuallyState(DeviceState.Stopped);
        Assert.Empty(_connections);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.8")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-161")]
    [Trait("Requirement", "SDS-OPC-212")]
    public async Task Entering_misconfigured_publishes_bad_for_the_tags_of_the_last_valid_configuration()
    {
        var tag = _config.Configuration.Tags[0];
        await StartAsync();
        await EventuallyState(DeviceState.Connected);

        _config.Configuration = new DeviceConfiguration(InvalidDevice(), [FakeDeviceConfigurationProvider.ActiveTag()]);
        Send(DeviceCommand.DeviceConfig);

        await EventuallyState(DeviceState.Misconfigured);
        await Eventually(() => BadPublishedFor(tag));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.7")]
    [Trait("Requirement", "FDS-OPC-19.5")]
    [Trait("Requirement", "FDS-OPC-23.3")]
    [Trait("Requirement", "FDS-OPC-17.14")]
    [Trait("Requirement", "SDS-OPC-43")]
    [Trait("Requirement", "SDS-OPC-164")]
    public async Task Shutdown_publishes_bad_then_closes_the_session_and_ends_without_error()
    {
        var tag = _config.Configuration.Tags[0];
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var connection = LastConnection;
        var badBeforeClose = false;
        connection.OnClose = () => badBeforeClose = BadPublishedFor(tag);

        await Worker.StopAsync(CancellationToken.None);

        Assert.Equal(1, connection.CloseCount);
        Assert.True(badBeforeClose);
        Assert.True(Worker.ExecuteTask!.IsCompletedSuccessfully);
        Assert.Equal(DeviceState.Stopped, Worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.3")]
    [Trait("Requirement", "SDS-OPC-135")]
    public async Task Unexpected_exception_never_ends_the_worker()
    {
        var calls = 0;
        NextConnection = () => ++calls == 1 ? throw new InvalidOperationException("boom") : new FakeOpcUaConnection();

        await StartAsync();
        await Eventually(() => _log.Entries.Any(e => e.Level == LogLevel.Error && e.Exception?.Message == "boom"));
        AssertAlive();
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        _time.Fake.Advance(FiveSeconds);

        await EventuallyState(DeviceState.Connected);
    }

    private TagValueChanged? BadFor(Tag tag)
        => _publisher.PriorityBatches.SelectMany(b => b).FirstOrDefault(m => m.TagId == tag.Id && m.Quality == Quality.Bad);

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.6")]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "FDS-OPC-17.24")]
    [Trait("Requirement", "SDS-OPC-161")]
    [Trait("Requirement", "SDS-OPC-172")]
    public async Task Sdk_loss_event_enters_connecting_and_publishes_bad_stamped_with_the_last_server_contact()
    {
        var tag = _config.Configuration.Tags[0];
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var contact = new DateTime(2026, 12, 14, 7, 59, 58, DateTimeKind.Utc);
        LastConnection.LastServerContact = contact;

        LastConnection.StartReconnecting();

        await EventuallyState(DeviceState.Connecting);
        await Eventually(() => BadFor(tag) is not null);
        Assert.Equal(contact, BadFor(tag)!.Timestamp);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "FDS-OPC-17.24")]
    [Trait("Requirement", "SDS-OPC-172")]
    [Trait("Requirement", "SDS-OPC-311")]
    public async Task Disconnected_publishes_bad_stamped_with_the_last_server_contact()
    {
        var tag = _config.Configuration.Tags[0];
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var contact = new DateTime(2026, 12, 14, 7, 59, 58, DateTimeKind.Utc);
        LastConnection.LastServerContact = contact;

        LastConnection.Disconnect();

        await EventuallyState(DeviceState.Connecting);
        await Eventually(() => BadFor(tag) is not null);
        Assert.Equal(contact, BadFor(tag)!.Timestamp);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.4")]
    [Trait("Requirement", "FDS-OPC-12.6")]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "FDS-OPC-17.26")]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-41")]
    [Trait("Requirement", "SDS-OPC-161")]
    [Trait("Requirement", "SDS-OPC-172")]
    [Trait("Requirement", "SDS-OPC-311")]
    [Trait("Requirement", "SDS-OPC-312")]
    public async Task Server_silence_enters_connecting_without_stopped_until_the_retry_connects_again()
    {
        var tag = _config.Configuration.Tags[0];
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var contact = new DateTime(2026, 12, 14, 7, 59, 57, DateTimeKind.Utc);
        LastConnection.LastServerContact = contact;

        LastConnection.FallSilent();

        await EventuallyState(DeviceState.Connecting);
        await Eventually(() => BadFor(tag) is not null);
        Assert.Equal(contact, BadFor(tag)!.Timestamp);
        await Eventually(() => LastConnection.DisposeCount == 1);
        Assert.Equal(0, LastConnection.CloseCount);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.Equal(DeviceState.Connecting, Worker.State);

        _time.Fake.Advance(FiveSeconds);

        await Eventually(() => _connections.Count == 2 && Worker.State == DeviceState.Connected);
        Assert.Contains(_log.Entries, e => e.Message.Contains("Connected -> Connecting"));
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("-> Stopped") || e.Message.Contains("-> Faulted"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.19")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "FDS-OPC-05.5")]
    [Trait("Requirement", "SDS-OPC-209")]
    [Trait("Requirement", "SDS-OPC-210")]
    [Trait("Requirement", "SDS-OPC-285")]
    public async Task Valid_config_with_a_stop_command_in_force_leaves_misconfigured_to_stopped()
    {
        _config.Configuration = new DeviceConfiguration(InvalidDevice(), []);
        await StartAsync();
        await EventuallyState(DeviceState.Misconfigured);
        Send(DeviceCommand.Stop);
        await EventuallyState(DeviceState.Stopped);
        Send(DeviceCommand.DeviceConfig);
        await EventuallyState(DeviceState.Misconfigured);

        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        Send(DeviceCommand.DeviceConfig);

        await EventuallyState(DeviceState.Stopped);
        Assert.Empty(_connections);
    }

    [Theory]
    [InlineData(501, 1)]
    [InlineData(500, 0)]
    [Trait("Requirement", "FDS-OPC-22.7")]
    [Trait("Requirement", "SDS-OPC-160")]
    public async Task Publishing_interval_above_500_ms_logs_a_warning_naming_the_device(int publishingInterval, int warnings)
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        DeviceSettingsSerializer.Serialize(device, new OpcUaSettings
        {
            EndpointUrl = "opc.tcp://localhost:4840",
            PublishingInterval = publishingInterval,
            SilenceLimit = 3000
        });
        _config.Configuration = new DeviceConfiguration(device, []);

        await StartAsync();
        await EventuallyState(DeviceState.Connected);

        Assert.Equal(warnings, _log.Entries.Count(e => e.Level == LogLevel.Warning && e.Message.Contains("PLC_1") && e.Message.Contains("publishing interval")));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.9")]
    [Trait("Requirement", "FDS-OPC-05.10")]
    [Trait("Requirement", "FDS-OPC-19.1")]
    [Trait("Requirement", "FDS-OPC-20.2")]
    [Trait("Requirement", "SDS-OPC-290")]
    [Trait("Requirement", "SDS-OPC-292")]
    [Trait("Requirement", "SDS-OPC-293")]
    [Trait("Requirement", "SDS-OPC-133")]
    [Trait("Requirement", "SDS-OPC-141")]
    [Trait("Requirement", "SDS-OPC-355")]
    public async Task Failed_device_config_reload_keeps_the_connection_and_state_and_retries_after_the_retry_delay()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var first = LastConnection;
        _config.Failure = new HttpRequestException("ManagementService unreachable");

        Send(DeviceCommand.DeviceConfig);

        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.Equal(2, _config.LoadCount);
        Assert.Equal(0, first.CloseCount);
        Assert.Single(_connections);
        Assert.Equal(DeviceState.Connected, Worker.State);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error && e.Exception is HttpRequestException && e.Message.Contains("PLC_1"));

        _config.Failure = null;
        _time.Fake.Advance(FiveSeconds - TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, _config.LoadCount);
        _time.Fake.Advance(TimeSpan.FromMilliseconds(1));

        await Eventually(() => _connections.Count == 2 && Worker.State == DeviceState.Connected);
        Assert.Equal(1, first.CloseCount);
        Assert.Equal(3, _config.LoadCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-05.9")]
    [Trait("Requirement", "FDS-OPC-19.1")]
    [Trait("Requirement", "SDS-OPC-294")]
    [Trait("Requirement", "SDS-OPC-292")]
    [Trait("Requirement", "SDS-OPC-293")]
    [Trait("Requirement", "SDS-OPC-281")]
    public async Task Failed_tag_config_reload_applies_no_tags_and_retries_after_the_retry_delay()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        _config.Failure = new HttpRequestException("ManagementService unreachable");

        Send(DeviceCommand.TagConfig);

        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.Empty(LastConnection.AppliedTags);
        Assert.Equal(DeviceState.Connected, Worker.State);

        var added = FakeDeviceConfigurationProvider.ActiveTag();
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), [added]);
        _config.Failure = null;
        _time.Fake.Advance(FiveSeconds);

        await Eventually(() => !LastConnection.AppliedTags.IsEmpty);
        Assert.Equal([added.Id], LastConnection.AppliedTags.Single().Select(t => t.Id));
        Assert.Single(_connections);
        Assert.Equal(0, LastConnection.CloseCount);
        Assert.Equal(DeviceState.Connected, Worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.9")]
    [Trait("Requirement", "FDS-OPC-17.23")]
    [Trait("Requirement", "FDS-OPC-19.1")]
    [Trait("Requirement", "SDS-OPC-291")]
    [Trait("Requirement", "SDS-OPC-292")]
    [Trait("Requirement", "SDS-OPC-293")]
    public async Task Failed_reload_of_a_stopped_device_keeps_stopped_instead_of_faulted_and_retries()
    {
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(enabled: false), []);
        await StartAsync();
        await Eventually(() => _config.LoadCount == 1);
        _config.Failure = new HttpRequestException("ManagementService unreachable");

        Send(DeviceCommand.DeviceConfig);

        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.Equal(2, _config.LoadCount);
        Assert.Equal(DeviceState.Stopped, Worker.State);
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("-> Faulted"));

        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        _config.Failure = null;
        _time.Fake.Advance(FiveSeconds);

        await EventuallyState(DeviceState.Connected);
        Assert.Equal(3, _config.LoadCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.9")]
    [Trait("Requirement", "FDS-OPC-17.21")]
    [Trait("Requirement", "SDS-OPC-292")]
    [Trait("Requirement", "SDS-OPC-293")]
    public async Task Failed_reload_while_misconfigured_keeps_misconfigured_and_retries()
    {
        _config.Configuration = new DeviceConfiguration(InvalidDevice(), []);
        await StartAsync();
        await EventuallyState(DeviceState.Misconfigured);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        _config.Failure = new HttpRequestException("ManagementService unreachable");

        _time.Fake.Advance(FiveSeconds);

        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.Equal(2, _config.LoadCount);
        Assert.Equal(DeviceState.Misconfigured, Worker.State);
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("-> Faulted"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.8")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "SDS-OPC-289")]
    public async Task Invalid_configuration_loaded_after_a_stop_command_still_enters_misconfigured()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        Send(DeviceCommand.Stop);
        await EventuallyState(DeviceState.Stopped);

        _config.Configuration = new DeviceConfiguration(InvalidDevice(), []);
        Send(DeviceCommand.DeviceConfig);

        await EventuallyState(DeviceState.Misconfigured);
        Assert.Single(_connections);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.23")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "SDS-OPC-289")]
    [Trait("Requirement", "SDS-OPC-291")]
    public async Task Failed_load_after_a_stop_command_without_a_loaded_configuration_still_enters_faulted()
    {
        _config.Failure = new HttpRequestException("ManagementService unreachable");
        await StartAsync();
        await EventuallyState(DeviceState.Faulted);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Send(DeviceCommand.Stop);
        await EventuallyState(DeviceState.Stopped);

        _time.Fake.Advance(FiveSeconds);

        await EventuallyState(DeviceState.Faulted);
        Assert.Equal(2, _config.LoadCount);
        Assert.Empty(_connections);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "SDS-OPC-131")]
    [Trait("Requirement", "SDS-OPC-129")]
    public async Task Every_state_change_is_reported_to_the_device_state_publisher()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);

        Send(DeviceCommand.Stop);
        await EventuallyState(DeviceState.Stopped);

        Assert.Equal([DeviceState.Connecting, DeviceState.Connected, DeviceState.Stopped], _states.Reported);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "SDS-OPC-285")]
    public async Task Stop_command_while_connecting_enters_stopped_and_starts_no_attempt()
    {
        var gate = new TaskCompletionSource();
        NextConnection = () => new FakeOpcUaConnection { ConnectGate = gate.Task };
        await StartAsync();
        await EventuallyState(DeviceState.Connecting);

        Send(DeviceCommand.Stop);

        await EventuallyState(DeviceState.Stopped);
        Assert.Equal(1, LastConnection.CloseCount);
        _time.Fake.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(_connections);
        Assert.Equal(DeviceState.Stopped, Worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "SDS-OPC-285")]
    public async Task Stop_command_after_an_sdk_loss_event_enters_stopped_and_starts_no_attempt()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        LastConnection.StartReconnecting();
        await EventuallyState(DeviceState.Connecting);

        Send(DeviceCommand.Stop);

        await EventuallyState(DeviceState.Stopped);
        Assert.Equal(1, LastConnection.CloseCount);
        _time.Fake.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(_connections);
        Assert.Equal(DeviceState.Stopped, Worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.7")]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "FDS-OPC-17.26")]
    [Trait("Requirement", "SDS-OPC-295")]
    [Trait("Requirement", "SDS-OPC-302")]
    [Trait("Requirement", "SDS-OPC-312")]
    public async Task Server_silence_is_handled_while_a_reload_is_unanswered_and_the_reload_runs_again()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var gate = new TaskCompletionSource();
        _config.Gate = gate.Task;
        Send(DeviceCommand.DeviceConfig);
        await Eventually(() => _config.LoadCount == 2);

        LastConnection.FallSilent();

        await EventuallyState(DeviceState.Connecting);
        await Eventually(() => _config.CancelledCount == 1);
        await Eventually(() => _config.LoadCount == 3);
        gate.SetResult();
        await Eventually(() => _connections.Count == 2 && Worker.State == DeviceState.Connected);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.7")]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "SDS-OPC-295")]
    [Trait("Requirement", "SDS-OPC-285")]
    [Trait("Requirement", "SDS-OPC-302")]
    [Trait("Requirement", "SDS-OPC-355")]
    [Trait("Requirement", "SDS-OPC-356")]
    public async Task Stop_command_is_handled_while_a_reload_is_unanswered()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var gate = new TaskCompletionSource();
        _config.Gate = gate.Task;
        Send(DeviceCommand.DeviceConfig);
        await Eventually(() => _config.LoadCount == 2);

        Send(DeviceCommand.Stop);

        await EventuallyState(DeviceState.Stopped);
        Assert.Equal(1, LastConnection.CloseCount);
        await Eventually(() => _config.CancelledCount == 1);
        gate.SetResult();
        await Eventually(() => _config.LoadCount == 3);
        _time.Fake.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(_connections);
        Assert.Equal(DeviceState.Stopped, Worker.State);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.7")]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-17.22")]
    [Trait("Requirement", "SDS-OPC-295")]
    [Trait("Requirement", "SDS-OPC-285")]
    [Trait("Requirement", "SDS-OPC-355")]
    [Trait("Requirement", "SDS-OPC-356")]
    public async Task Stop_command_is_handled_while_connecting_with_an_unanswered_reload()
    {
        var connectGate = new TaskCompletionSource();
        NextConnection = () => new FakeOpcUaConnection { ConnectGate = connectGate.Task };
        await StartAsync();
        await EventuallyState(DeviceState.Connecting);
        _config.Gate = new TaskCompletionSource().Task;
        Send(DeviceCommand.DeviceConfig);
        await Eventually(() => _config.LoadCount == 2);

        Send(DeviceCommand.Stop);

        await EventuallyState(DeviceState.Stopped);
        Assert.Single(_connections);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "SDS-OPC-356")]
    [Trait("Requirement", "SDS-OPC-294")]
    public async Task Stop_command_during_an_unanswered_tag_reload_stops_and_applies_no_tags()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        _config.Gate = new TaskCompletionSource().Task;
        Send(DeviceCommand.TagConfig);
        await Eventually(() => _config.LoadCount == 2);

        Send(DeviceCommand.Stop);

        await EventuallyState(DeviceState.Stopped);
        Assert.Equal(1, LastConnection.CloseCount);
        Assert.Empty(LastConnection.AppliedTags);
        Assert.Single(_connections);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.1")]
    [Trait("Requirement", "SDS-OPC-133")]
    [Trait("Requirement", "SDS-OPC-354")]
    public async Task Start_command_after_a_failed_load_is_ignored_without_a_log_entry()
    {
        _config.Failure = new HttpRequestException("ManagementService unreachable");
        await StartAsync();
        await EventuallyState(DeviceState.Faulted);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());

        Send(DeviceCommand.Start);
        _config.Failure = null;
        Send(DeviceCommand.DeviceConfig);

        await EventuallyState(DeviceState.Connected);
        Assert.Equal(2, _config.LoadCount);
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("ignored"));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.7")]
    [Trait("Requirement", "FDS-OPC-05.9")]
    [Trait("Requirement", "FDS-OPC-18.4")]
    [Trait("Requirement", "SDS-OPC-295")]
    [Trait("Requirement", "SDS-OPC-292")]
    [Trait("Requirement", "SDS-OPC-293")]
    [Trait("Requirement", "SDS-OPC-298")]
    public async Task Timed_out_reload_keeps_the_connection_marks_the_configuration_outdated_until_the_next_load()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        Assert.False(_states.ConfigurationOutdated);
        // HttpClient reports its timeout as a TaskCanceledException holding a TimeoutException.
        _config.Failure = new TaskCanceledException("timed out", new TimeoutException());

        Send(DeviceCommand.DeviceConfig);

        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.True(_states.ConfigurationOutdated);
        Assert.Equal(DeviceState.Connected, Worker.State);
        Assert.Single(_connections);
        Assert.Equal(0, LastConnection.CloseCount);

        _config.Failure = null;
        _time.Fake.Advance(FiveSeconds);

        await Eventually(() => _connections.Count == 2 && Worker.State == DeviceState.Connected);
        Assert.False(_states.ConfigurationOutdated);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.9")]
    [Trait("Requirement", "FDS-OPC-18.4")]
    [Trait("Requirement", "SDS-OPC-317")]
    public async Task Synchronous_provider_throw_on_reload_keeps_the_connection_and_marks_the_configuration_outdated()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        _config.ThrowSynchronously = true;
        _config.Failure = new InvalidOperationException("Device section missing");

        Send(DeviceCommand.DeviceConfig);

        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        Assert.True(_states.ConfigurationOutdated);
        Assert.Equal(DeviceState.Connected, Worker.State);
        Assert.Single(_connections);
        Assert.Equal(0, LastConnection.CloseCount);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error && e.Exception?.Message == "Device section missing");
        AssertAlive();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.4")]
    [Trait("Requirement", "FDS-OPC-17.23")]
    [Trait("Requirement", "SDS-OPC-298")]
    [Trait("Requirement", "SDS-OPC-291")]
    public async Task Failed_first_load_without_a_loaded_configuration_is_not_marked_outdated()
    {
        _config.Failure = new HttpRequestException("ManagementService unreachable");
        await StartAsync();
        await EventuallyState(DeviceState.Faulted);

        Assert.DoesNotContain(true, _states.OutdatedReports);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.9")]
    [Trait("Requirement", "FDS-OPC-05.1")]
    [Trait("Requirement", "SDS-OPC-301")]
    public async Task Tag_config_change_while_a_failed_device_reload_is_pending_reloads_the_device()
    {
        await StartAsync();
        await EventuallyState(DeviceState.Connected);
        var first = LastConnection;
        _config.Failure = new HttpRequestException("ManagementService unreachable");
        Send(DeviceCommand.DeviceConfig);
        Assert.Equal(FiveSeconds, await _time.NextTimerAsync());
        _config.Failure = null;

        Send(DeviceCommand.TagConfig);

        await Eventually(() => _connections.Count == 2 && Worker.State == DeviceState.Connected);
        Assert.Equal(1, first.CloseCount);
        Assert.Empty(first.AppliedTags);
        Assert.Equal(3, _config.LoadCount);
        Assert.False(_states.ConfigurationOutdated);
    }

}
