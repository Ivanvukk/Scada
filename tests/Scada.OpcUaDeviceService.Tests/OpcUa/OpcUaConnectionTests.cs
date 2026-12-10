using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Opc.Ua;
using Opc.Ua.Client.Subscriptions;
using Opc.Ua.Client.Subscriptions.MonitoredItems;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class OpcUaConnectionTests : IAsyncDisposable
{
    private readonly PipelineFactory _factory = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddLogging().BuildServiceProvider();
    private TagValuePipeline? _started;

    private OpcUaConnection CreateConnection(TagValuePipeline pipeline, ICredentialProvider? credentials = null,
        ILogger<OpcUaConnection>? logger = null)
    {
        var telemetry = new ServiceProviderTelemetryContext(_services);
        var environment = new HostingEnvironment { ContentRootPath = Path.GetTempPath() };
        var applicationFactory = new OpcUaApplicationFactory(environment, Options.Create(new OpcUaOptions()), telemetry, _factory.Time);
        return new OpcUaConnection(applicationFactory, new OpcUaUserIdentityFactory(credentials ?? new FakeCredentialProvider()), telemetry,
            pipeline, _factory.Filter, _factory.Time, logger ?? NullLogger<OpcUaConnection>.Instance);
    }

    private async Task StartAsync(TagValuePipeline pipeline)
    {
        await pipeline.StartAsync(CancellationToken.None);
        _started = pipeline;
    }

    public async ValueTask DisposeAsync()
    {
        if (_started is not null)
        {
            await _started.StopAsync(CancellationToken.None);
            _started.Dispose();
        }

        await _services.DisposeAsync();
    }

    private static DataValueChange Change(Tag tag, DataValue value, Exception? nameFailure = null)
        => new(new FakeMonitoredItem(tag.Id.ToString(), nameFailure), value, null!);

    private ValueTask Notify(OpcUaConnection connection, params DataValueChange[] changes)
        => connection.OnDataChangeNotificationAsync(null!, 1, _factory.Now, changes, default, []);

    private static MonitoredItemOptions ItemOptions(OpcUaSettings? settings)
        => OpcUaConnection.ItemOptions(new MonitoredItemOptions { StartNodeId = NodeId.Parse("ns=2;s=Level") },
            new Tag { ScanRate = 250 }, settings);

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.8")]
    [Trait("Requirement", "FDS-OPC-10.9")]
    [Trait("Requirement", "SDS-OPC-258")]
    [Trait("Requirement", "SDS-OPC-259")]
    public void Configured_queue_size_and_overflow_policy_are_requested_for_the_monitored_item()
    {
        var discardOldest = ItemOptions(new OpcUaSettings { QueueSize = 10, DiscardOldest = true });
        var discardNewest = ItemOptions(new OpcUaSettings { QueueSize = 1, DiscardOldest = false });

        Assert.Equal((10u, true), (discardOldest.QueueSize, discardOldest.DiscardOldest));
        Assert.Equal((1u, false), (discardNewest.QueueSize, discardNewest.DiscardOldest));
        Assert.Equal(TimeSpan.FromMilliseconds(250), discardOldest.SamplingInterval);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.10")]
    [Trait("Requirement", "FDS-OPC-10.11")]
    [Trait("Requirement", "SDS-OPC-258")]
    [Trait("Requirement", "SDS-OPC-259")]
    public void Unconfigured_queue_size_and_overflow_policy_keep_the_sdk_defaults()
    {
        var defaults = new MonitoredItemOptions { StartNodeId = NodeId.Parse("ns=2;s=Level") };

        var options = ItemOptions(new OpcUaSettings());

        Assert.Equal((defaults.QueueSize, defaults.DiscardOldest), (options.QueueSize, options.DiscardOldest));
    }

    public static TheoryData<OpcUaSecurityMode, MessageSecurityMode> SecurityModes() => new()
    {
        { OpcUaSecurityMode.None, MessageSecurityMode.None },
        { OpcUaSecurityMode.Sign, MessageSecurityMode.Sign },
        { OpcUaSecurityMode.SignAndEncrypt, MessageSecurityMode.SignAndEncrypt }
    };

    [Theory]
    [MemberData(nameof(SecurityModes))]
    [Trait("Requirement", "FDS-OPC-06.1")]
    [Trait("Requirement", "SDS-OPC-37")]
    public void Session_connects_to_the_configured_endpoint_with_the_configured_security_mode(OpcUaSecurityMode mode, MessageSecurityMode expected)
    {
        var settings = new OpcUaSettings { EndpointUrl = "opc.tcp://plc01:4840", SecurityMode = mode };

        var arguments = OpcUaConnection.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), settings);

        Assert.Equal(("opc.tcp://plc01:4840", expected), (arguments.EndpointUrl, arguments.SecurityMode));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.2")]
    [Trait("Requirement", "SDS-OPC-38")]
    public void Session_requests_the_configured_session_timeout()
    {
        var arguments = OpcUaConnection.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), new OpcUaSettings { SessionTimeout = 45000 });

        Assert.Equal(TimeSpan.FromMilliseconds(45000), arguments.SessionTimeout);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.3")]
    [Trait("Requirement", "SDS-OPC-39")]
    public void Session_is_named_scada_followed_by_the_device_name()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Name = "Boiler_7";

        var arguments = OpcUaConnection.SessionArguments(device, new OpcUaSettings());

        Assert.Equal("Scada.Boiler_7", arguments.SessionName);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-06.4")]
    [Trait("Requirement", "SDS-OPC-40")]
    public void Reconnect_attempts_are_spaced_by_the_reconnect_period()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.ReconnectPeriod = 7500;
        var defaults = new Opc.Ua.Client.ReconnectPolicyOptions();

        var options = OpcUaConnection.ReconnectOptions(defaults, device);

        Assert.Equal(TimeSpan.FromMilliseconds(7500), options.InitialDelay);
        Assert.Equal(TimeSpan.FromMilliseconds(7500), options.MaxDelay);
        Assert.Equal(defaults with { InitialDelay = options.InitialDelay, MaxDelay = options.MaxDelay }, options);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-22.9")]
    [Trait("Requirement", "SDS-OPC-260")]
    public async Task One_thousand_active_tags_are_all_added_as_monitored_items()
    {
        var connection = CreateConnection(_factory.Create());
        var subscription = new RecordingSubscription();
        var tags = Enumerable.Range(0, 1000).Select(i => new Tag { Id = Guid.NewGuid(), Address = $"ns=2;i={i + 1}", ScanRate = 1000 }).ToList();

        foreach (var tag in tags)
        {
            await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);
        }

        Assert.Equal(tags.Select(t => t.Id.ToString()), subscription.Added.Select(a => a.Name));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.4")]
    [Trait("Requirement", "FDS-OPC-22.4")]
    [Trait("Requirement", "SDS-OPC-197")]
    [Trait("Requirement", "SDS-OPC-99")]
    public async Task Notification_callback_returns_synchronously_while_the_broker_never_confirms()
    {
        _factory.Publisher.Gate = _ => new TaskCompletionSource().Task;
        var pipeline = _factory.Create(queueCapacity: 2, maxBatchSize: 1);
        await StartAsync(pipeline);
        var connection = CreateConnection(pipeline);
        var tags = Enumerable.Range(0, 5).Select(_ => PipelineFactory.NewTag()).ToList();
        tags.ForEach(connection.TrackTag);

        for (var round = 0; round < 3; round++)
        {
            var changes = tags.Select(t => Change(t, PipelineFactory.Good(new Variant(round * 10.0), _factory.Now))).ToArray();

            var result = Notify(connection, changes);

            Assert.True(result.IsCompletedSuccessfully);
        }

        await _factory.Publisher.NextBatchAsync();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.6")]
    [Trait("Requirement", "SDS-OPC-138")]
    public async Task Failure_processing_one_value_does_not_stop_the_other_values_of_the_notification()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var connection = CreateConnection(pipeline);
        var first = PipelineFactory.NewTag();
        var broken = PipelineFactory.NewTag();
        var last = PipelineFactory.NewTag();
        connection.TrackTag(first);
        connection.TrackTag(broken);
        connection.TrackTag(last);

        var result = Notify(connection,
            Change(first, PipelineFactory.Good(new Variant(1.0), _factory.Now)),
            Change(broken, PipelineFactory.Good(new Variant(2.0), _factory.Now), new InvalidOperationException("broken item")),
            Change(last, PipelineFactory.Good(new Variant(3.0), _factory.Now)));

        Assert.True(result.IsCompletedSuccessfully);
        var published = new List<Guid>();
        while (published.Count < 2)
        {
            published.AddRange((await _factory.Publisher.NextBatchAsync()).Select(m => m.TagId));
        }

        Assert.Equal(new[] { first.Id, last.Id }.Order(), published.Order());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "SDS-OPC-91")]
    [Trait("Requirement", "SDS-OPC-99")]
    public async Task Notification_value_is_processed_and_published_by_the_value_reader()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var connection = CreateConnection(pipeline);
        var tag = PipelineFactory.NewTag(DataType.Int32);
        connection.TrackTag(tag);

        await Notify(connection, Change(tag, PipelineFactory.Good(new Variant(41.5), _factory.Now)));

        var batch = await _factory.Publisher.NextBatchAsync();
        Assert.Equal(42, Assert.Single(batch).Value);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.7")]
    [Trait("Requirement", "FDS-OPC-19.5")]
    [Trait("Requirement", "SDS-OPC-128")]
    [Trait("Requirement", "SDS-OPC-137")]
    [Trait("Requirement", "SDS-OPC-179")]
    public async Task Close_raises_stopped_once_and_dispose_raises_no_state_change()
    {
        var connection = CreateConnection(_factory.Create());
        var states = new List<Scada.Domain.Devices.DeviceState>();
        connection.StateChanged += states.Add;

        await connection.DisposeAsync();
        Assert.Empty(states);

        await connection.CloseAsync(CancellationToken.None);
        Assert.Equal([Scada.Domain.Devices.DeviceState.Stopped], states);
        Assert.False(connection.Completion.IsCompleted);
    }

    private static Device UserNameDevice()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Authentication = DeviceAuthentication.UserName;
        device.CredentialId = Guid.NewGuid();
        return device;
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.5")]
    [Trait("Requirement", "SDS-OPC-62")]
    public async Task Connect_creates_the_identity_from_the_factory_after_raising_connecting()
    {
        var connection = CreateConnection(_factory.Create());
        var states = new List<DeviceState>();
        connection.StateChanged += states.Add;

        var ex = await Assert.ThrowsAsync<CredentialException>(() =>
            connection.ConnectAsync(UserNameDevice(), new OpcUaSettings(), [], CancellationToken.None));

        Assert.Equal("Credential", ex.MissingItem);
        Assert.Equal([DeviceState.Connecting], states);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-09.6")]
    [Trait("Requirement", "SDS-OPC-62")]
    [Trait("Requirement", "SDS-OPC-65")]
    public async Task Missing_user_certificate_file_leaves_connect_unchanged()
    {
        var device = UserNameDevice();
        device.Authentication = DeviceAuthentication.Certificate;
        var credentials = new FakeCredentialProvider(new DeviceCredential { CertificatePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pfx") });
        var connection = CreateConnection(_factory.Create(), credentials);

        await Assert.ThrowsAsync<FileNotFoundException>(() => connection.ConnectAsync(device, new OpcUaSettings(), [], CancellationToken.None));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-24.1")]
    [Trait("Requirement", "FDS-OPC-24.2")]
    [Trait("Requirement", "FDS-OPC-25.1")]
    [Trait("Requirement", "FDS-OPC-25.2")]
    [Trait("Requirement", "SDS-OPC-174")]
    [Trait("Requirement", "SDS-OPC-175")]
    [Trait("Requirement", "SDS-OPC-176")]
    [Trait("Requirement", "SDS-OPC-177")]
    public async Task Every_attempt_start_warns_about_auto_accept_security_mode_none_and_unencrypted_credentials()
    {
        var log = new ListLogger<OpcUaConnection>();
        var settings = new OpcUaSettings { SecurityMode = OpcUaSecurityMode.None, AutoAcceptUntrustedCertificates = true };

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var connection = CreateConnection(_factory.Create(), logger: log);
            await Assert.ThrowsAsync<CredentialException>(() => connection.ConnectAsync(UserNameDevice(), settings, [], CancellationToken.None));
        }

        var warnings = log.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message).ToArray();
        Assert.Equal(6, warnings.Length);
        Assert.All(warnings, w => Assert.Contains("PLC_1", w));
        Assert.Equal(2, warnings.Count(w => w.Contains("auto-accept", StringComparison.Ordinal)));
        Assert.Equal(2, warnings.Count(w => w.Contains("security mode None set", StringComparison.Ordinal)));
        Assert.Equal(2, warnings.Count(w => w.Contains("user name and password may cross the network unencrypted", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(OpcUaSecurityMode.SignAndEncrypt, DeviceAuthentication.UserName, 0)]
    [InlineData(OpcUaSecurityMode.Sign, DeviceAuthentication.UserName, 0)]
    [InlineData(OpcUaSecurityMode.None, DeviceAuthentication.Certificate, 1)]
    [Trait("Requirement", "FDS-OPC-24.2")]
    [Trait("Requirement", "FDS-OPC-25.1")]
    [Trait("Requirement", "SDS-OPC-175")]
    [Trait("Requirement", "SDS-OPC-176")]
    public async Task Secure_settings_add_no_warning(OpcUaSecurityMode mode, DeviceAuthentication authentication, int warnings)
    {
        var log = new ListLogger<OpcUaConnection>();
        var device = UserNameDevice();
        device.Authentication = authentication;
        var connection = CreateConnection(_factory.Create(), logger: log);

        await Assert.ThrowsAsync<CredentialException>(() => connection.ConnectAsync(device, new OpcUaSettings { SecurityMode = mode }, [], CancellationToken.None));

        Assert.Equal(warnings, log.Count(LogLevel.Warning));
    }
}
