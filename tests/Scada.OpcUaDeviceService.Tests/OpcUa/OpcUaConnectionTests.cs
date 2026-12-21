using System.Text.Json.Nodes;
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
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using SubscriptionState = Opc.Ua.Client.Subscriptions.SubscriptionState;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class OpcUaConnectionTests : IAsyncDisposable
{
    private readonly PipelineFactory _factory = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddLogging().BuildServiceProvider();
    private TagValuePipeline? _started;

    private OpcUaConnection CreateConnection(TagValuePipeline pipeline, ICredentialProvider? credentials = null,
        ILogger<OpcUaConnection>? logger = null, TimeProvider? time = null)
    {
        var telemetry = new ServiceProviderTelemetryContext(_services);
        var environment = new HostingEnvironment { ContentRootPath = Path.GetTempPath() };
        var applicationFactory = new OpcUaApplicationFactory(environment, Options.Create(new OpcUaOptions()), telemetry, _factory.Time);
        return new OpcUaConnection(applicationFactory, new OpcUaUserIdentityFactory(credentials ?? new FakeCredentialProvider()), telemetry,
            pipeline, _factory.Filter, time ?? _factory.Time,
            new DiscoveryResultPublisher(Options.Create(new RabbitMqOptions()), _factory.Time, NullLogger<DiscoveryResultPublisher>.Instance),
            logger ?? NullLogger<OpcUaConnection>.Instance);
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
    [Trait("Requirement", "FDS-OPC-08.4")]
    [Trait("Requirement", "FDS-OPC-08.5")]
    [Trait("Requirement", "SDS-OPC-306")]
    public void Session_checks_the_endpoint_host_name_against_the_server_certificate()
    {
        var arguments = OpcUaConnection.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), new OpcUaSettings());

        Assert.True(arguments.CheckDomain);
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
    [Trait("Requirement", "FDS-OPC-10.1")]
    [Trait("Requirement", "FDS-OPC-22.9")]
    [Trait("Requirement", "SDS-OPC-66")]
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
    [Trait("Requirement", "FDS-OPC-22.4")]
    [Trait("Requirement", "SDS-OPC-91")]
    [Trait("Requirement", "SDS-OPC-99")]
    [Trait("Requirement", "SDS-OPC-157")]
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
    [Trait("Requirement", "FDS-OPC-17.14")]
    [Trait("Requirement", "FDS-OPC-17.15")]
    [Trait("Requirement", "FDS-OPC-19.5")]
    [Trait("Requirement", "SDS-OPC-263")]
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

    [Fact]
    [Trait("Requirement", "FDS-OPC-24.1")]
    [Trait("Requirement", "FDS-OPC-24.2")]
    [Trait("Requirement", "FDS-OPC-25.1")]
    [Trait("Requirement", "SDS-OPC-174")]
    [Trait("Requirement", "SDS-OPC-175")]
    [Trait("Requirement", "SDS-OPC-176")]
    public async Task Sdk_reconnecting_state_adds_no_insecure_setting_warning()
    {
        var log = new ListLogger<OpcUaConnection>();
        var settings = new OpcUaSettings { SecurityMode = OpcUaSecurityMode.None, AutoAcceptUntrustedCertificates = true };
        var connection = CreateConnection(_factory.Create(), logger: log);
        await Assert.ThrowsAsync<CredentialException>(() => connection.ConnectAsync(UserNameDevice(), settings, [], CancellationToken.None));
        Assert.Equal(3, log.Count(LogLevel.Warning));

        connection.OnConnectionStateChanged(null, new Opc.Ua.Client.ConnectionStateChangedEventArgs { NewState = Opc.Ua.Client.ConnectionState.Reconnecting });

        Assert.Equal(3, log.Count(LogLevel.Warning));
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

    private async Task<TagValueChanged> NextBadAsync()
    {
        var batch = await _factory.Publisher.NextBatchAsync();
        return Assert.Single(batch);
    }

    private static Tag ValidTag() => new() { Id = Guid.NewGuid(), Name = "T", Address = "ns=2;s=Level", ScanRate = 250 };

    [Theory]
    [InlineData(100, 10u)]
    [InlineData(300, 3u)]
    [InlineData(500, 2u)]
    [InlineData(1000, 1u)]
    [InlineData(3000, 1u)]
    [Trait("Requirement", "FDS-OPC-23.9")]
    [Trait("Requirement", "SDS-OPC-165")]
    public void Keep_alive_count_requests_at_most_1000_ms_or_one_publishing_interval(int publishingInterval, uint expected)
    {
        Assert.Equal(expected, OpcUaConnection.KeepAliveCount(publishingInterval));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.2")]
    [Trait("Requirement", "FDS-OPC-22.5")]
    [Trait("Requirement", "FDS-OPC-23.9")]
    [Trait("Requirement", "SDS-OPC-67")]
    [Trait("Requirement", "SDS-OPC-158")]
    [Trait("Requirement", "SDS-OPC-165")]
    public void Subscription_uses_the_configured_publishing_interval_unchanged_and_is_enabled()
    {
        var options = OpcUaConnection.CreateSubscriptionOptions(new SubscriptionOptions { PublishingEnabled = false },
            new OpcUaSettings { PublishingInterval = 250 });

        Assert.Equal(TimeSpan.FromMilliseconds(250), options.PublishingInterval);
        Assert.True(options.PublishingEnabled);
        Assert.Equal(4u, options.KeepAliveCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.4")]
    [Trait("Requirement", "SDS-OPC-69")]
    [Trait("Requirement", "SDS-OPC-328")]
    public async Task First_value_on_a_new_connection_is_published_regardless_of_deadband()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var tag = PipelineFactory.NewTag(DataType.Double, deadband: 100);
        var first = CreateConnection(pipeline);
        first.TrackTag(tag);
        await Notify(first, Change(tag, PipelineFactory.Good(new Variant(5.0), _factory.Now)));
        Assert.Equal(5.0, Assert.Single(await _factory.Publisher.NextBatchAsync()).Value);
        // The next attempt resets the filter before it adds new monitored items to its new subscription.
        _factory.Filter.Reset();
        var next = CreateConnection(pipeline);
        next.TrackTag(tag);

        await Notify(next, Change(tag, PipelineFactory.Good(new Variant(5.0), _factory.Now)));

        Assert.Equal(5.0, Assert.Single(await _factory.Publisher.NextBatchAsync()).Value);
    }

    [Theory]
    // 3 × 10 = 30 < 10000 / 100 = 100
    [InlineData(100, 10000, 100u)]
    // Rounded up: 10001 / 100 = 100.01
    [InlineData(100, 10001, 101u)]
    // 3 × 10 = 30 > 2000 / 100 = 20
    [InlineData(100, 2000, 30u)]
    // 3 × 1 = 3 > 1000 / 2000 rounded up = 1
    [InlineData(2000, 1000, 3u)]
    [InlineData(1000, 60000, 60u)]
    [Trait("Requirement", "FDS-OPC-10.2")]
    [Trait("Requirement", "SDS-OPC-165")]
    [Trait("Requirement", "SDS-OPC-307")]
    public void Subscription_lifetime_count_covers_the_session_timeout_and_three_keep_alives(int publishingInterval, int sessionTimeout, uint expected)
    {
        var options = OpcUaConnection.CreateSubscriptionOptions(new SubscriptionOptions(),
            new OpcUaSettings { PublishingInterval = publishingInterval, SessionTimeout = sessionTimeout });

        Assert.Equal(expected, options.LifetimeCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.3")]
    [Trait("Requirement", "FDS-OPC-10.7")]
    [Trait("Requirement", "FDS-OPC-22.5")]
    [Trait("Requirement", "SDS-OPC-68")]
    [Trait("Requirement", "SDS-OPC-72")]
    [Trait("Requirement", "SDS-OPC-158")]
    public async Task Monitored_item_samples_the_value_attribute_of_the_tag_address_at_the_scan_rate()
    {
        var connection = CreateConnection(_factory.Create());
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        tag.ScanRate = 50;

        await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        var options = Assert.Single(subscription.Added).Options;
        Assert.Equal(NodeId.Parse("ns=2;s=Level"), options.StartNodeId);
        Assert.Equal(Attributes.Value, options.AttributeId);
        Assert.Equal(TimeSpan.FromMilliseconds(50), options.SamplingInterval);
    }

    public static TheoryData<string, Action<Tag>> InvalidTags() => new()
    {
        { "FDS-OPC-02.9", t => t.ScanRate = 0 },
        { "FDS-OPC-02.9", t => t.ScanRate = -5 },
        { "FDS-OPC-02.10", t => t.Deadband = -0.1 },
        { "FDS-OPC-14.4", t => (t.RawMin, t.RawMax, t.ScaledMin, t.ScaledMax) = (10, 10, 0, 100) },
        { "FDS-OPC-14.5", t => (t.RawMin, t.RawMax) = (0, 10) },
        { "FDS-OPC-14.15", t => t.ScaledMax = 100 }
    };

    [Theory]
    [MemberData(nameof(InvalidTags))]
    [Trait("Requirement", "FDS-OPC-02.9")]
    [Trait("Requirement", "FDS-OPC-02.10")]
    [Trait("Requirement", "FDS-OPC-11.6")]
    [Trait("Requirement", "FDS-OPC-11.7")]
    [Trait("Requirement", "FDS-OPC-14.4")]
    [Trait("Requirement", "FDS-OPC-14.5")]
    [Trait("Requirement", "FDS-OPC-14.15")]
    [Trait("Requirement", "SDS-OPC-15")]
    [Trait("Requirement", "SDS-OPC-169")]
    [Trait("Requirement", "SDS-OPC-170")]
    [Trait("Requirement", "SDS-OPC-361")]
    public async Task Invalid_tag_is_published_bad_with_no_value_and_not_monitored(string rule, Action<Tag> makeInvalid)
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(pipeline, logger: log);
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        makeInvalid(tag);

        await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        Assert.Empty(subscription.Added);
        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(tag.Id.ToString()));
        Assert.NotEmpty(rule);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "FDS-OPC-11.2")]
    [Trait("Requirement", "FDS-OPC-11.3")]
    [Trait("Requirement", "SDS-OPC-73")]
    [Trait("Requirement", "SDS-OPC-74")]
    [Trait("Requirement", "SDS-OPC-75")]
    public async Task Invalid_address_is_logged_published_bad_and_the_other_tags_are_still_monitored()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(pipeline, logger: log);
        var subscription = new RecordingSubscription();
        var broken = ValidTag();
        broken.Name = "Broken";
        broken.Address = "ns=x;q=?";
        var next = ValidTag();

        await connection.AddTagAsync(subscription.Subscription, broken, CancellationToken.None);
        await connection.AddTagAsync(subscription.Subscription, next, CancellationToken.None);

        Assert.Equal([next.Id.ToString()], subscription.Added.Select(a => a.Name));
        Assert.Equal(new TagValueChanged(broken.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        var error = Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
        Assert.NotNull(error.Exception);
        var properties = log.Properties.Single(p => p.Any(kv => kv.Key == "Address"));
        Assert.Equal(("Broken", broken.Id, "ns=x;q=?"),
            ((string)properties.First(kv => kv.Key == "TagName").Value!, (Guid)properties.First(kv => kv.Key == "TagId").Value!,
                (string)properties.First(kv => kv.Key == "Address").Value!));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "FDS-OPC-11.5")]
    [Trait("Requirement", "SDS-OPC-276")]
    [Trait("Requirement", "SDS-OPC-277")]
    public async Task Refused_monitored_item_is_logged_and_published_bad()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(pipeline, logger: log);
        var subscription = new RecordingSubscription { Refuse = true };
        var tag = ValidTag();

        await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Contains(log.Properties, p => p.Any(kv => kv.Key == "StatusCode") && p.Any(kv => kv.Key == "TagId" && Equals(kv.Value, tag.Id)));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "FDS-OPC-11.5")]
    [Trait("Requirement", "SDS-OPC-284")]
    [Trait("Requirement", "SDS-OPC-277")]
    [Trait("Requirement", "SDS-OPC-288")]
    public async Task Item_rejected_by_the_server_is_logged_with_its_status_code_published_bad_and_removed()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(pipeline, logger: log);
        var subscription = new RecordingSubscription();
        var rejected = ValidTag();
        var accepted = ValidTag();
        await connection.ApplyTagsAsync(subscription.Subscription, [rejected, accepted], CancellationToken.None);
        subscription.Reject(rejected.Id.ToString(), StatusCodes.BadNodeIdUnknown);

        connection.ReportRejectedItems(subscription.Items);
        connection.ReportRejectedItems(subscription.Items);

        Assert.Equal(new TagValueChanged(rejected.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        var entry = Assert.Single(log.Properties, p => p.Any(kv => kv.Key == "StatusCode"));
        Assert.Contains("BadNodeIdUnknown", entry.First(kv => kv.Key == "StatusCode").Value?.ToString());
        Assert.Equal(1, log.Count(LogLevel.Error));
        Assert.Equal([accepted.Id.ToString()], subscription.Names);
    }

    [Theory]
    [InlineData(SubscriptionState.Created, 1)]
    [InlineData(SubscriptionState.Modified, 1)]
    [InlineData(SubscriptionState.Opened, 0)]
    [InlineData(SubscriptionState.Error, 0)]
    [InlineData(SubscriptionState.Deleted, 0)]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "SDS-OPC-284")]
    public async Task Rejected_items_are_reported_only_when_the_subscription_is_created_or_modified(SubscriptionState state, int reported)
    {
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(_factory.Create(), logger: log);
        var subscription = new RecordingSubscription();
        var rejected = ValidTag();
        await connection.ApplyTagsAsync(subscription.Subscription, [rejected], CancellationToken.None);
        subscription.Reject(rejected.Id.ToString(), StatusCodes.BadNodeIdUnknown);

        await connection.OnSubscriptionStateChangedAsync(subscription.Subscription, state, default, CancellationToken.None);

        Assert.Equal(reported, log.Properties.Count(p => p.Any(kv => kv.Key == "StatusCode")));
        Assert.Equal(1 - reported, subscription.Names.Count);
    }

    private int BadCount(Tag tag)
        => _factory.Publisher.PriorityBatches.SelectMany(b => b).Count(m => m.TagId == tag.Id && m.Quality == Quality.Bad);

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "SDS-OPC-33")]
    [Trait("Requirement", "SDS-OPC-74")]
    [Trait("Requirement", "SDS-OPC-254")]
    [Trait("Requirement", "SDS-OPC-283")]
    [Trait("Requirement", "SDS-OPC-284")]
    [Trait("Requirement", "SDS-OPC-287")]
    public async Task Applying_the_same_tag_configuration_twice_reports_each_error_tag_once()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(pipeline, logger: log);
        var subscription = new RecordingSubscription();
        var invalid = ValidTag();
        invalid.ScanRate = 0;
        var badAddress = ValidTag();
        badAddress.Address = "ns=x;q=?";
        var rejected = ValidTag();
        IReadOnlyList<Tag> tags = [invalid, badAddress, rejected];
        await connection.ApplyTagsAsync(subscription.Subscription, tags, CancellationToken.None);
        subscription.Reject(rejected.Id.ToString(), StatusCodes.BadNodeIdUnknown);
        connection.ReportRejectedItems(subscription.Items);

        await connection.ApplyTagsAsync(subscription.Subscription, tags, CancellationToken.None);

        // The Bad reader publishes in order, so a confirmed sentinel means every earlier Bad was published.
        await pipeline.PublishTagErrorAsync(ValidTag()).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, log.Count(LogLevel.Error));
        Assert.Equal((1, 1, 1), (BadCount(invalid), BadCount(badAddress), BadCount(rejected)));
        Assert.Single(subscription.Added);
        Assert.Empty(subscription.Names);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-254")]
    [Trait("Requirement", "SDS-OPC-287")]
    public async Task Removed_error_tag_is_not_republished_when_the_broker_becomes_available()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var connection = CreateConnection(pipeline);
        var subscription = new RecordingSubscription();
        var invalid = ValidTag();
        invalid.ScanRate = 0;
        var valid = ValidTag();
        valid.DataType = DataType.Double;
        await connection.ApplyTagsAsync(subscription.Subscription, [invalid, valid], CancellationToken.None);
        Assert.Equal(invalid.Id, (await NextBadAsync()).TagId);
        await Notify(connection, Change(valid, PipelineFactory.Good(new Variant(1.0), _factory.Now)));
        Assert.Equal(valid.Id, Assert.Single(await _factory.Publisher.NextBatchAsync()).TagId);

        await connection.ApplyTagsAsync(subscription.Subscription, [valid], CancellationToken.None);
        _factory.Publisher.RaiseBrokerAvailable();
        // A later value queues behind every republished value, so the batches up to it hold the whole republish.
        await Notify(connection, Change(valid, PipelineFactory.Good(new Variant(2.0), _factory.Now)));

        var published = new List<TagValueChanged>();
        while (!published.Any(m => Equals(m.Value, 2.0)))
        {
            published.AddRange(await _factory.Publisher.NextBatchAsync());
        }

        Assert.DoesNotContain(published, m => m.TagId == invalid.Id);
        Assert.Contains(published, m => m.TagId == valid.Id && Equals(m.Value, 1.0));
    }

    [Theory]
    [InlineData(501, 1)]
    [InlineData(500, 0)]
    [Trait("Requirement", "FDS-OPC-22.7")]
    [Trait("Requirement", "SDS-OPC-186")]
    public async Task Scan_rate_above_500_ms_logs_a_warning_naming_the_tag(int scanRate, int warnings)
    {
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(_factory.Create(), logger: log);
        var tag = ValidTag();
        tag.Name = "Slow_Tag";
        tag.ScanRate = scanRate;

        await connection.AddTagAsync(new RecordingSubscription().Subscription, tag, CancellationToken.None);

        Assert.Equal(warnings, log.Entries.Count(e => e.Level == LogLevel.Warning && e.Message.Contains("Slow_Tag")));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "SDS-OPC-166")]
    [Trait("Requirement", "SDS-OPC-173")]
    public async Task Notifications_keep_alives_and_connected_set_the_last_server_contact()
    {
        var connection = CreateConnection(_factory.Create());
        var start = _factory.Now;

        connection.RaiseState(DeviceState.Connected);
        Assert.Equal(start, connection.LastServerContact);

        _factory.Time.Advance(TimeSpan.FromMilliseconds(300));
        await connection.OnKeepAliveNotificationAsync(null!, 1, _factory.Now, default);
        Assert.Equal(start.AddMilliseconds(300), connection.LastServerContact);

        _factory.Time.Advance(TimeSpan.FromMilliseconds(300));
        await Notify(connection);
        Assert.Equal(start.AddMilliseconds(600), connection.LastServerContact);
        Assert.Equal(DateTimeKind.Utc, connection.LastServerContact.Kind);
    }

    /// <summary>Clock that a test may set backwards, as another thread's earlier reading would be.</summary>
    private sealed class SettableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "SDS-OPC-173")]
    public async Task Connected_never_lowers_the_last_server_contact()
    {
        var time = new SettableTimeProvider(_factory.Time.GetUtcNow());
        var connection = CreateConnection(_factory.Create(), time: time);
        var contact = time.Now.UtcDateTime;
        await connection.OnKeepAliveNotificationAsync(null!, 1, contact, default);

        time.Now = time.Now.AddMilliseconds(-500);
        connection.RaiseState(DeviceState.Connected);
        Assert.Equal(contact, connection.LastServerContact);

        time.Now = time.Now.AddMilliseconds(700);
        connection.RaiseState(DeviceState.Connected);
        Assert.Equal(contact.AddMilliseconds(200), connection.LastServerContact);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "FDS-OPC-12.6")]
    [Trait("Requirement", "SDS-OPC-265")]
    [Trait("Requirement", "SDS-OPC-311")]
    public async Task Silence_for_the_silence_limit_while_connected_completes_with_server_silent()
    {
        var connection = CreateConnection(_factory.Create());
        connection.RaiseState(DeviceState.Connected);
        connection.StartSilenceWatchdog(TimeSpan.FromMilliseconds(2000));

        await AdvanceAsync(TimeSpan.FromMilliseconds(1000));
        await connection.OnKeepAliveNotificationAsync(null!, 1, _factory.Now, default);
        await AdvanceAsync(TimeSpan.FromMilliseconds(1900));
        Assert.False(connection.Completion.IsCompleted);

        await AdvanceAsync(TimeSpan.FromMilliseconds(100));

        Assert.Equal(ConnectionEndReason.ServerSilent, await connection.Completion.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "SDS-OPC-265")]
    public async Task Silence_while_not_connected_does_not_complete_the_connection()
    {
        var connection = CreateConnection(_factory.Create());
        connection.RaiseState(DeviceState.Connected);
        connection.StartSilenceWatchdog(TimeSpan.FromMilliseconds(2000));
        connection.RaiseState(DeviceState.Connecting);

        await AdvanceAsync(TimeSpan.FromMilliseconds(5000));

        Assert.False(connection.Completion.IsCompleted);
    }

    private async Task AdvanceAsync(TimeSpan duration)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += OpcUaConnection.SilenceCheckPeriod)
        {
            _factory.Time.Advance(OpcUaConnection.SilenceCheckPeriod);
            await Task.Yield();
            await Task.Delay(1);
        }
    }

    [Theory]
    [InlineData(500, 3u, 500, 1)]
    [InlineData(500, 2u, 500, 0)]
    [InlineData(300, 2u, 500, 1)]
    [InlineData(300, 3u, 300, 0)]
    [InlineData(2000, 1u, 2000, 0)]
    [InlineData(2000, 2u, 2000, 1)]
    [Trait("Requirement", "FDS-OPC-23.9")]
    [Trait("Requirement", "FDS-OPC-23.10")]
    [Trait("Requirement", "SDS-OPC-286")]
    public void Revised_keep_alive_interval_above_the_requested_one_logs_a_warning_with_its_value(
        int requestedPublishingInterval, uint revisedKeepAliveCount, int revisedPublishingInterval, int warnings)
    {
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(_factory.Create(), logger: log);
        var revised = TimeSpan.FromMilliseconds(revisedPublishingInterval) * revisedKeepAliveCount;

        connection.CheckKeepAliveInterval(revisedKeepAliveCount, TimeSpan.FromMilliseconds(revisedPublishingInterval),
            OpcUaConnection.RequestedKeepAliveInterval(requestedPublishingInterval));

        Assert.Equal(warnings, log.Count(LogLevel.Warning));
        if (warnings > 0)
        {
            Assert.Contains(log.Properties, p => p.Any(kv => kv.Key == "KeepAliveInterval" && Equals(kv.Value, revised.TotalMilliseconds)));
        }
    }

    [Theory]
    [InlineData(3u, 1)]
    [InlineData(2u, 0)]
    [Trait("Requirement", "FDS-OPC-23.10")]
    [Trait("Requirement", "SDS-OPC-286")]
    public async Task Created_subscription_with_a_revised_keep_alive_interval_above_the_requested_one_logs_a_warning(
        uint revisedKeepAliveCount, int warnings)
    {
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(_factory.Create(), logger: log);
        // The failed credential check leaves the settings of the attempt in place, as a real attempt does.
        await Assert.ThrowsAsync<CredentialException>(() => connection.ConnectAsync(
            UserNameDevice(), new OpcUaSettings { EndpointUrl = "opc.tcp://plc01:4840", PublishingInterval = 500 }, [], CancellationToken.None));
        var subscription = new RecordingSubscription
        {
            CurrentKeepAliveCount = revisedKeepAliveCount,
            CurrentPublishingInterval = TimeSpan.FromMilliseconds(500)
        };

        await connection.OnSubscriptionStateChangedAsync(subscription.Subscription, SubscriptionState.Created, default, CancellationToken.None);

        var revised = 500.0 * revisedKeepAliveCount;
        Assert.Equal(warnings, log.Properties.Count(p => p.Any(kv => kv.Key == "KeepAliveInterval" && Equals(kv.Value, revised))));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.1")]
    [Trait("Requirement", "SDS-OPC-139")]
    public async Task Attempt_start_and_outcome_are_logged_with_device_endpoint_and_outcome()
    {
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(_factory.Create(), logger: log);
        var settings = new OpcUaSettings { EndpointUrl = "opc.tcp://plc01:4840" };

        await Assert.ThrowsAsync<CredentialException>(() => connection.ConnectAsync(UserNameDevice(), settings, [], CancellationToken.None));

        var outcomes = log.Properties
            .Where(p => p.Any(kv => kv.Key == "Outcome"))
            .Select(p => (p.First(kv => kv.Key == "DeviceName").Value, p.First(kv => kv.Key == "EndpointUrl").Value, p.First(kv => kv.Key == "Outcome").Value))
            .ToArray();
        Assert.Equal(
            [("PLC_1", "opc.tcp://plc01:4840", "AttemptStarted"), ("PLC_1", "opc.tcp://plc01:4840", "Failed: CredentialException")],
            outcomes.Select(o => ((string)o.Item1!, (string)o.Item2!, (string)o.Item3!)));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.11")]
    [Trait("Requirement", "SDS-OPC-329")]
    public async Task Structure_type_left_unloaded_is_logged_at_error_with_device_and_data_type()
    {
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(_factory.Create(), logger: log);
        await Assert.ThrowsAsync<CredentialException>(() => connection.ConnectAsync(UserNameDevice(), new OpcUaSettings(), [], CancellationToken.None));
        var before = log.Entries.Count;
        var loaded = new ExpandedNodeId(NodeId.Parse("ns=3;i=1001"));
        var unloaded = new ExpandedNodeId(NodeId.Parse("ns=3;i=1002"));

        connection.ReportUnloadedStructureTypes([(loaded, "LoadedType"), (unloaded, "BrokenType")], id => id == loaded);

        var (level, _, message) = Assert.Single(log.Entries.Skip(before));
        Assert.Equal(LogLevel.Error, level);
        Assert.Contains("BrokenType", message, StringComparison.Ordinal);
        Assert.Contains("PLC_1", message, StringComparison.Ordinal);
        var properties = Assert.Single(log.Properties.Skip(before));
        Assert.Contains(properties, p => p.Key == "DataTypeName" && Equals(p.Value, "BrokenType"));
        Assert.Contains(properties, p => p.Key == "DeviceName" && Equals(p.Value, "PLC_1"));
    }

    private const string MachineNamespace = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/";

    private static NamespaceTable NamespacesWith(int extraBefore)
    {
        var table = new NamespaceTable();
        for (var i = 0; i < extraBefore; i++)
        {
            table.GetIndexOrAppend($"urn:other:{i}");
        }

        table.GetIndexOrAppend(MachineNamespace);
        return table;
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-11.3")]
    [Trait("Requirement", "FDS-EMAP-11.4")]
    [Trait("Requirement", "FDS-EMAP-11.5")]
    [Trait("Requirement", "SDS-EMAP-02")]
    [Trait("Requirement", "SDS-EMAP-03")]
    public void Euromap_session_is_created_only_for_the_euromap77_profile()
    {
        Assert.NotNull(OpcUaConnection.CreateEuromapSession(new OpcUaSettings { InterfaceProfile = InterfaceProfile.Euromap77 }));
        Assert.Null(OpcUaConnection.CreateEuromapSession(new OpcUaSettings { InterfaceProfile = InterfaceProfile.None }));
        Assert.Null(OpcUaConnection.CreateEuromapSession(new OpcUaSettings()));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-09.1")]
    [Trait("Requirement", "SDS-EMAP-10")]
    public void Basic256_security_policy_is_passed_to_the_endpoint_selection()
    {
        var settings = new OpcUaSettings { SecurityMode = OpcUaSecurityMode.Sign, SecurityPolicy = OpcUaSecurityPolicy.Basic256 };

        var arguments = OpcUaConnection.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), settings);

        Assert.Equal((SecurityPolicies.Basic256, MessageSecurityMode.Sign), (arguments.SecurityPolicyUri, arguments.SecurityMode));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-09.4")]
    [Trait("Requirement", "SDS-EMAP-09")]
    [Trait("Requirement", "SDS-EMAP-10")]
    [Trait("Requirement", "SDS-OPC-37")]
    public void Without_a_security_policy_the_endpoint_selection_keeps_the_null_policy()
    {
        var arguments = OpcUaConnection.SessionArguments(FakeDeviceConfigurationProvider.ValidDevice(), new OpcUaSettings());

        Assert.Null(arguments.SecurityPolicyUri);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-09.5")]
    [Trait("Requirement", "SDS-EMAP-12")]
    public async Task Every_attempt_start_with_basic256_logs_a_warning_naming_the_device()
    {
        var log = new ListLogger<OpcUaConnection>();
        var settings = new OpcUaSettings { SecurityMode = OpcUaSecurityMode.Sign, SecurityPolicy = OpcUaSecurityPolicy.Basic256 };

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var connection = CreateConnection(_factory.Create(), logger: log);
            await Assert.ThrowsAsync<CredentialException>(() => connection.ConnectAsync(UserNameDevice(), settings, [], CancellationToken.None));
        }

        var warnings = log.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message).ToArray();
        Assert.Equal(2, warnings.Length);
        Assert.All(warnings, w => Assert.Equal("Device PLC_1 has security policy Basic256 set", w));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-09.4")]
    [Trait("Requirement", "FDS-EMAP-09.5")]
    [Trait("Requirement", "SDS-EMAP-12")]
    public async Task Attempt_start_without_a_security_policy_logs_no_basic256_warning()
    {
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(_factory.Create(), logger: log);

        await Assert.ThrowsAsync<CredentialException>(() =>
            connection.ConnectAsync(UserNameDevice(), new OpcUaSettings { SecurityMode = OpcUaSecurityMode.Sign }, [], CancellationToken.None));

        Assert.DoesNotContain(log.Entries, e => e.Message.Contains("Basic256", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 4)]
    [Trait("Requirement", "FDS-EMAP-01.1")]
    [Trait("Requirement", "FDS-EMAP-01.2")]
    [Trait("Requirement", "SDS-EMAP-13")]
    [Trait("Requirement", "SDS-EMAP-14")]
    public async Task Namespace_uri_address_is_monitored_at_the_namespace_index_of_the_current_session(int extraBefore, ushort expectedIndex)
    {
        var connection = CreateConnection(_factory.Create());
        connection.NamespaceUris = NamespacesWith(extraBefore);
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        tag.Address = $"nsu={MachineNamespace};s=Level";

        await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        var options = Assert.Single(subscription.Added).Options;
        Assert.Equal(new NodeId("Level", expectedIndex), options.StartNodeId);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-01.3")]
    [Trait("Requirement", "FDS-EMAP-01.4")]
    [Trait("Requirement", "FDS-EMAP-01.5")]
    [Trait("Requirement", "SDS-EMAP-15")]
    [Trait("Requirement", "SDS-EMAP-16")]
    [Trait("Requirement", "SDS-EMAP-17")]
    [Trait("Requirement", "SDS-OPC-74")]
    public async Task Unknown_namespace_uri_is_logged_published_bad_and_the_other_tags_are_still_monitored()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(pipeline, logger: log);
        connection.NamespaceUris = NamespacesWith(1);
        var subscription = new RecordingSubscription();
        var unknown = ValidTag();
        unknown.Name = "Unknown";
        unknown.Address = "nsu=urn:not-on-this-server;s=Level";
        var next = ValidTag();
        next.Address = $"nsu={MachineNamespace};s=Level";

        await connection.AddTagAsync(subscription.Subscription, unknown, CancellationToken.None);
        await connection.AddTagAsync(subscription.Subscription, next, CancellationToken.None);

        Assert.Equal([next.Id.ToString()], subscription.Added.Select(a => a.Name));
        Assert.Equal(new TagValueChanged(unknown.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
        var properties = log.Properties.Single(p => p.Any(kv => kv.Key == "Address"));
        Assert.Equal(("Unknown", unknown.Id, unknown.Address),
            ((string)properties.First(kv => kv.Key == "TagName").Value!, (Guid)properties.First(kv => kv.Key == "TagId").Value!,
                (string)properties.First(kv => kv.Key == "Address").Value!));
    }

    private const string DiNamespace = "http://opcfoundation.org/UA/DI/";
    private static readonly NodeId ImmNode = new("IMM_1", 1);
    private static readonly NodeId StateNode = new("IMM_1.Status.State", 1);

    private (OpcUaConnection Connection, FakeViewServices Views, ListLogger<OpcUaConnection> Log) BrowsePathConnection(TagValuePipeline pipeline)
    {
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(pipeline, logger: log);
        var table = NamespacesWith(0);
        table.GetIndexOrAppend(DiNamespace);
        var views = new FakeViewServices();
        connection.NamespaceUris = table;
        connection.ViewServices = views;
        return (connection, views, log);
    }

    private static Tag BrowsePathTag(string name = "State")
    {
        var tag = ValidTag();
        tag.Name = name;
        tag.Address = $"imm=IMM_1/{MachineNamespace}#Status/State";
        return tag;
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-02.1")]
    [Trait("Requirement", "FDS-EMAP-02.2")]
    [Trait("Requirement", "SDS-EMAP-18")]
    [Trait("Requirement", "SDS-EMAP-19")]
    [Trait("Requirement", "SDS-EMAP-112")]
    public async Task Browse_path_is_translated_from_the_imm_interface_and_its_target_is_monitored()
    {
        var (connection, views, _) = BrowsePathConnection(_factory.Create());
        views.Children.Add(FakeViewServices.Child("IMM_0", 1, new NodeId("IMM_0", 1)));
        views.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
        views.Translation = FakeViewServices.Targets(StateNode);
        var subscription = new RecordingSubscription();

        await connection.AddTagAsync(subscription.Subscription, BrowsePathTag(), CancellationToken.None);

        Assert.Equal(StateNode, Assert.Single(subscription.Added).Options.StartNodeId);
        var browsed = Assert.Single(views.Browsed);
        Assert.Equal((new NodeId(5001u, 2), ReferenceTypeIds.HierarchicalReferences, true), (browsed.NodeId, browsed.ReferenceTypeId, browsed.IncludeSubtypes));
        var translated = Assert.Single(views.Translated);
        Assert.Equal(ImmNode, translated.StartingNode);
        Assert.Equal([new QualifiedName("Status", 1), new QualifiedName("State", 1)], translated.RelativePath.Elements.Span.ToArray().Select(e => e.TargetName));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-02.2")]
    [Trait("Requirement", "SDS-EMAP-19")]
    public async Task Browse_path_is_resolved_again_on_every_add()
    {
        var (connection, views, _) = BrowsePathConnection(_factory.Create());
        views.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
        views.Translation = FakeViewServices.Targets(StateNode);
        var tag = BrowsePathTag();
        await connection.AddTagAsync(new RecordingSubscription().Subscription, tag, CancellationToken.None);
        var moved = new NodeId("IMM_1.Status.State.Moved", 1);
        views.Translation = FakeViewServices.Targets(moved);
        var next = new RecordingSubscription();

        await connection.AddTagAsync(next.Subscription, tag, CancellationToken.None);

        Assert.Equal(2, views.Translated.Count);
        Assert.Equal(moved, Assert.Single(next.Added).Options.StartNodeId);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-02.1")]
    [Trait("Requirement", "SDS-EMAP-112")]
    public async Task Imm_interface_is_matched_by_name_ignoring_its_namespace()
    {
        var (connection, views, _) = BrowsePathConnection(_factory.Create());
        var immInOtherNamespace = new NodeId("IMM_1", 2);
        views.Children.Add(FakeViewServices.Child("IMM_1", 2, immInOtherNamespace));
        views.Translation = FakeViewServices.Targets(StateNode);

        await connection.AddTagAsync(new RecordingSubscription().Subscription, BrowsePathTag(), CancellationToken.None);

        Assert.Equal(immInOtherNamespace, Assert.Single(views.Translated).StartingNode);
    }

    public static TheoryData<string, Action<FakeViewServices>> UnresolvedBrowsePaths() => new()
    {
        { "SDS-EMAP-112 no IMM interface of that name", v => v.Children.Add(FakeViewServices.Child("IMM_2", 1, new NodeId("IMM_2", 1))) },
        {
            "SDS-EMAP-112 two IMM interfaces of that name", v =>
            {
                v.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
                v.Children.Add(FakeViewServices.Child("IMM_1", 2, new NodeId("IMM_1", 2)));
                v.Translation = FakeViewServices.Targets(StateNode);
            }
        },
        {
            "SDS-EMAP-20 Bad translate result", v =>
            {
                v.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
                v.Translation = new BrowsePathResult { StatusCode = StatusCodes.BadNoMatch };
            }
        },
        {
            "SDS-EMAP-20 two targets", v =>
            {
                v.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
                v.Translation = FakeViewServices.Targets(StateNode, new NodeId("Other", 1));
            }
        },
        {
            "SDS-EMAP-20 no target", v =>
            {
                v.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
                v.Translation = FakeViewServices.Targets();
            }
        }
    };

    [Theory]
    [MemberData(nameof(UnresolvedBrowsePaths))]
    [Trait("Requirement", "FDS-EMAP-02.3")]
    [Trait("Requirement", "FDS-EMAP-02.4")]
    [Trait("Requirement", "FDS-EMAP-02.5")]
    [Trait("Requirement", "SDS-EMAP-112")]
    [Trait("Requirement", "SDS-EMAP-20")]
    [Trait("Requirement", "SDS-EMAP-21")]
    [Trait("Requirement", "SDS-EMAP-17")]
    [Trait("Requirement", "SDS-OPC-74")]
    public async Task Unresolved_browse_path_is_logged_published_bad_and_the_other_tags_are_still_monitored(string reason, Action<FakeViewServices> arrange)
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (connection, views, log) = BrowsePathConnection(pipeline);
        arrange(views);
        var subscription = new RecordingSubscription();
        var unresolved = BrowsePathTag("Unresolved");
        var next = ValidTag();

        await connection.AddTagAsync(subscription.Subscription, unresolved, CancellationToken.None);
        await connection.AddTagAsync(subscription.Subscription, next, CancellationToken.None);

        Assert.Equal([next.Id.ToString()], subscription.Added.Select(a => a.Name));
        Assert.Equal(new TagValueChanged(unresolved.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
        var properties = log.Properties.Single(p => p.Any(kv => kv.Key == "Address"));
        Assert.Equal(("Unresolved", unresolved.Id, unresolved.Address),
            ((string)properties.First(kv => kv.Key == "TagName").Value!, (Guid)properties.First(kv => kv.Key == "TagId").Value!,
                (string)properties.First(kv => kv.Key == "Address").Value!));
        Assert.NotEmpty(reason);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-02.3")]
    [Trait("Requirement", "FDS-EMAP-02.4")]
    [Trait("Requirement", "SDS-EMAP-20")]
    [Trait("Requirement", "SDS-EMAP-21")]
    [Trait("Requirement", "SDS-EMAP-109")]
    public async Task Browse_path_with_an_unknown_namespace_uri_is_not_resolved_and_not_translated()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (connection, views, log) = BrowsePathConnection(pipeline);
        views.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
        var subscription = new RecordingSubscription();
        var tag = BrowsePathTag();
        tag.Address = "imm=IMM_1/urn:not-on-this-server#Status";

        await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        Assert.Empty(subscription.Added);
        Assert.Empty(views.Translated);
        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-02.6")]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "SDS-EMAP-108")]
    [Trait("Requirement", "SDS-OPC-73")]
    public async Task Browse_path_with_invalid_syntax_takes_the_invalid_address_path()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (connection, views, _) = BrowsePathConnection(pipeline);
        var subscription = new RecordingSubscription();
        var tag = BrowsePathTag();
        tag.Address = $"imm=IMM_1/{MachineNamespace}Status";

        await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        Assert.Empty(subscription.Added);
        Assert.Empty(views.Browsed);
        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
    }

    private static readonly NodeId KindNode = new("Machine.Value", 1);
    private static readonly NodeId KindProperty = new("Machine.Value.Property", 1);

    private static (FakeViewServices Views, FakeAttributeServices Attributes) KindServices(NodeId? variableType = null)
    {
        var views = new FakeViewServices();
        if (variableType is not null)
        {
            views.Children.Add(new ReferenceDescription { NodeId = (ExpandedNodeId)variableType.Value, BrowseName = new QualifiedName("Type") });
        }

        return (views, new FakeAttributeServices());
    }

    private static async Task<ValueKind?> ReadKind(FakeViewServices views, FakeAttributeServices attributes)
        => (await OpcUaConnection.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), Guid.Empty, KindNode, CancellationToken.None)).Kind;

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "SDS-EMAP-128")]
    [Trait("Requirement", "SDS-EMAP-41")]
    public async Task OptionSetType_variable_gets_the_option_set_converter_with_its_option_set_values()
    {
        var (views, attributes) = KindServices(VariableTypeIds.OptionSetType);
        views.Translation = FakeViewServices.Targets(KindProperty);
        attributes.Values[KindProperty] = new DataValue(Variant.From((ArrayOf<LocalizedText>)new[] { new LocalizedText("en", "Heating"), new LocalizedText("en", "Cooling") }));

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.OptionSet, kind?.Type);
        Assert.Equal(new Dictionary<long, string> { [0] = "Heating", [1] = "Cooling" }, kind!.Names);
        var element = Assert.Single(Assert.Single(views.Translated).RelativePath.Elements.Span.ToArray());
        Assert.Equal((ReferenceTypeIds.HasProperty, new QualifiedName("OptionSetValues")), (element.ReferenceTypeId, element.TargetName));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.6")]
    [Trait("Requirement", "SDS-EMAP-131")]
    [Trait("Requirement", "SDS-EMAP-41")]
    public async Task MultiStateValueDiscreteType_variable_gets_the_multi_state_converter_with_its_enum_values()
    {
        var (views, attributes) = KindServices(VariableTypeIds.MultiStateValueDiscreteType);
        views.Translation = FakeViewServices.Targets(KindProperty);
        var entry = new EnumValueType { Value = 3, DisplayName = new LocalizedText("en", "Setup") };
        attributes.Values[KindProperty] = new DataValue(Variant.From((ArrayOf<ExtensionObject>)new[] { new ExtensionObject(entry, false) }));

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.MultiState, kind?.Type);
        Assert.Equal(new Dictionary<long, string> { [3] = "Setup" }, kind!.Names);
        Assert.Equal(new QualifiedName("EnumValues"), Assert.Single(Assert.Single(views.Translated).RelativePath.Elements.Span.ToArray()).TargetName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "SDS-EMAP-128")]
    [Trait("Requirement", "SDS-EMAP-129")]
    public async Task OptionSetType_variable_without_good_option_set_values_keeps_the_option_set_converter_without_names(bool propertyExists)
    {
        var (views, attributes) = KindServices(VariableTypeIds.OptionSetType);
        if (propertyExists)
        {
            // The property exists, but its read is Bad.
            views.Translation = FakeViewServices.Targets(KindProperty);
        }

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.OptionSet, kind?.Type);
        Assert.Empty(kind!.Names);
        Assert.True(TagValueConverter.TryConvert(new Variant((uint)5), DataType.Int32, kind, out var result));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 5, "names": [] }"""), Assert.IsType<JsonObject>(result)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Requirement", "FDS-EMAP-04.6")]
    [Trait("Requirement", "SDS-EMAP-131")]
    [Trait("Requirement", "SDS-EMAP-132")]
    public async Task MultiStateValueDiscreteType_variable_without_good_enum_values_keeps_the_multi_state_converter_without_names(bool propertyExists)
    {
        var (views, attributes) = KindServices(VariableTypeIds.MultiStateValueDiscreteType);
        if (propertyExists)
        {
            // The property exists, but its read is Bad.
            views.Translation = FakeViewServices.Targets(KindProperty);
        }

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.MultiState, kind?.Type);
        Assert.Empty(kind!.Names);
        Assert.True(TagValueConverter.TryConvert(new Variant(3), DataType.Int32, kind, out var result));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 3, "name": null }"""), Assert.IsType<JsonObject>(result)));
    }

    [Theory]
    [Trait("Requirement", "FDS-EMAP-04.7")]
    [Trait("Requirement", "FDS-EMAP-04.8")]
    [Trait("Requirement", "SDS-EMAP-38")]
    [Trait("Requirement", "SDS-EMAP-39")]
    [Trait("Requirement", "SDS-EMAP-41")]
    [InlineData(290u, (int)ValueKindType.Duration)]
    [InlineData(30u, (int)ValueKindType.Image)]
    [InlineData(2003u, (int)ValueKindType.Image)]
    public async Task Duration_and_image_data_types_get_their_converter(uint dataTypeId, int expected)
    {
        var (views, attributes) = KindServices();
        attributes.Values[KindNode] = new DataValue(Variant.From(new NodeId(dataTypeId)));

        var kind = await ReadKind(views, attributes);

        Assert.Equal((ValueKindType)expected, kind?.Type);
        Assert.Equal(Attributes.DataType, Assert.Single(attributes.Reads).AttributeId);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.4")]
    [Trait("Requirement", "SDS-EMAP-34")]
    [Trait("Requirement", "SDS-EMAP-41")]
    public async Task Enumeration_data_type_gets_the_enumeration_converter_with_its_enum_definition()
    {
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        var dataType = new NodeId(3000u, 1);
        attributes.Values[KindNode] = new DataValue(Variant.From(dataType));
        var definition = new EnumDefinition { Fields = new[] { new EnumField { Value = 1, Name = "Production" } } };
        attributes.Values[dataType] = new DataValue(new Variant(new ExtensionObject(definition, false)));

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.Enumeration, kind?.Type);
        Assert.Equal(new Dictionary<long, string> { [1] = "Production" }, kind!.Names);
        Assert.Equal((dataType, Attributes.DataTypeDefinition), (attributes.Reads[1].NodeId, attributes.Reads[1].AttributeId));
    }

    [Fact]
    [Trait("Requirement", "SDS-EMAP-41")]
    public async Task Data_type_without_enum_definition_keeps_the_data_type_conversion()
    {
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        attributes.Values[KindNode] = new DataValue(Variant.From(DataTypeIds.Double));

        Assert.Null(await ReadKind(views, attributes));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.12")]
    [Trait("Requirement", "SDS-EMAP-35")]
    [Trait("Requirement", "SDS-EMAP-41")]
    public async Task Enumeration_tag_of_a_euromap_device_is_published_as_value_and_name()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var connection = CreateConnection(pipeline);
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        var dataType = new NodeId(3000u, 1);
        attributes.Values[KindNode] = new DataValue(Variant.From(dataType));
        var definition = new EnumDefinition { Fields = new[] { new EnumField { Value = 1, Name = "Production" } } };
        attributes.Values[dataType] = new DataValue(new Variant(new ExtensionObject(definition, false)));
        connection.NamespaceUris = NamespacesWith(0);
        connection.ViewServices = views;
        connection.AttributeServices = attributes;
        connection.TypeTree = AnalogTypes;
        var tag = ValidTag();
        tag.Address = "ns=1;s=Machine.Value";
        tag.DataType = DataType.Json;
        await connection.AddTagAsync(new RecordingSubscription().Subscription, tag, CancellationToken.None);

        await Notify(connection, Change(tag, PipelineFactory.Good(new Variant(1), _factory.Now)));

        var published = Assert.Single(await _factory.Publisher.NextBatchAsync());
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse("""{ "value": 1, "name": "Production" }"""),
            Assert.IsType<System.Text.Json.Nodes.JsonObject>(published.Value)));
    }

    [Fact]
    [Trait("Requirement", "SDS-EMAP-41")]
    public async Task Without_attribute_services_no_value_kind_is_read_and_the_data_type_conversion_applies()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var connection = CreateConnection(pipeline);
        var views = new FakeViewServices();
        connection.NamespaceUris = NamespacesWith(0);
        connection.ViewServices = views;
        var tag = ValidTag();
        tag.DataType = DataType.Int32;
        await connection.AddTagAsync(new RecordingSubscription().Subscription, tag, CancellationToken.None);

        await Notify(connection, Change(tag, PipelineFactory.Good(new Variant(1), _factory.Now)));

        Assert.Equal(1, Assert.Single(await _factory.Publisher.NextBatchAsync()).Value);
        Assert.Empty(views.Browsed);
    }

    // Standard analog VariableType hierarchy: AnalogItemType and AnalogUnitType are subtypes of BaseAnalogType.
    private static readonly FakeAsyncTypeTable AnalogTypes = CreateAnalogTypes();

    private static FakeAsyncTypeTable CreateAnalogTypes()
    {
        var types = new TypeTable(new NamespaceTable());
        types.AddSubtype(VariableTypeIds.BaseDataVariableType, NodeId.Null);
        types.AddSubtype(VariableTypeIds.DataItemType, VariableTypeIds.BaseDataVariableType);
        types.AddSubtype(VariableTypeIds.BaseAnalogType, VariableTypeIds.DataItemType);
        types.AddSubtype(VariableTypeIds.AnalogItemType, VariableTypeIds.BaseAnalogType);
        types.AddSubtype(VariableTypeIds.AnalogUnitType, VariableTypeIds.BaseAnalogType);
        types.AddSubtype(VariableTypeIds.TwoStateDiscreteType, VariableTypeIds.DataItemType);
        return new FakeAsyncTypeTable(types);
    }

    private static readonly NodeId UnitsProperty = new("Machine.Value.EngineeringUnits", 1);
    private static readonly NodeId RangeProperty = new("Machine.Value.EURange", 1);

    // The HasTypeDefinition browse returns the first reference, the property translation walks the rest by BrowseName.
    private static (FakeViewServices Views, FakeAttributeServices Attributes) AnalogServices(NodeId? variableType = null)
    {
        var views = new FakeViewServices();
        views.ChildrenOf[KindNode] =
        [
            new ReferenceDescription { NodeId = (ExpandedNodeId)(variableType ?? VariableTypeIds.AnalogItemType), BrowseName = new QualifiedName("Type") },
            FakeViewServices.Child("EngineeringUnits", 0, UnitsProperty),
            FakeViewServices.Child("EURange", 0, RangeProperty)
        ];
        return (views, new FakeAttributeServices());
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.9")]
    [Trait("Requirement", "SDS-EMAP-136")]
    public async Task AnalogItemType_variable_gives_its_engineering_units_and_eu_range_in_one_translate_and_one_read()
    {
        var (views, attributes) = AnalogServices();
        var tagId = Guid.NewGuid();
        var units = new EUInformation { DisplayName = new LocalizedText("en", "°C"), UnitId = 4408652 };
        attributes.Values[UnitsProperty] = new DataValue(new Variant(new ExtensionObject(units, false)));
        attributes.Values[RangeProperty] = new DataValue(new Variant(new ExtensionObject(new Opc.Ua.Range { Low = 0, High = 400 }, false)));

        var (_, analogItem) = await OpcUaConnection.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), tagId, KindNode, CancellationToken.None);

        Assert.Equal(new DiscoveredAnalogItem(tagId, new DiscoveredEngineeringUnits("°C", 4408652), new DiscoveredRange(0, 400)), analogItem);
        Assert.Equal(2, Assert.Single(views.Translated.GroupBy(p => p.StartingNode)).Count());
        Assert.Contains(attributes.Reads, r => r.NodeId == UnitsProperty);
        Assert.Contains(attributes.Reads, r => r.NodeId == RangeProperty);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.9")]
    [Trait("Requirement", "SDS-EMAP-136")]
    public async Task Analog_item_without_its_properties_has_null_engineering_units_and_eu_range()
    {
        var (views, attributes) = AnalogServices();
        var tagId = Guid.NewGuid();

        var (_, analogItem) = await OpcUaConnection.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), tagId, KindNode, CancellationToken.None);

        Assert.Equal(new DiscoveredAnalogItem(tagId, null, null), analogItem);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.9")]
    [Trait("Requirement", "SDS-EMAP-136")]
    public async Task Variable_of_another_type_is_no_analog_item_and_reads_no_properties()
    {
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        attributes.Values[KindNode] = new DataValue(Variant.From(DataTypeIds.Double));

        var (_, analogItem) = await OpcUaConnection.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), Guid.NewGuid(), KindNode, CancellationToken.None);

        Assert.Null(analogItem);
        Assert.Empty(views.Translated);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.9")]
    [Trait("Requirement", "SDS-EMAP-136")]
    public async Task AnalogUnitType_variable_is_an_analog_item_with_its_engineering_units_and_eu_range()
    {
        var (views, attributes) = AnalogServices(VariableTypeIds.AnalogUnitType);
        var tagId = Guid.NewGuid();
        var units = new EUInformation { DisplayName = new LocalizedText("en", "bar"), UnitId = 4342098 };
        attributes.Values[UnitsProperty] = new DataValue(new Variant(new ExtensionObject(units, false)));
        attributes.Values[RangeProperty] = new DataValue(new Variant(new ExtensionObject(new Opc.Ua.Range { Low = 0, High = 2500 }, false)));

        var (_, analogItem) = await OpcUaConnection.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), tagId, KindNode, CancellationToken.None);

        Assert.Equal(new DiscoveredAnalogItem(tagId, new DiscoveredEngineeringUnits("bar", 4342098), new DiscoveredRange(0, 2500)), analogItem);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.9")]
    [Trait("Requirement", "SDS-EMAP-136")]
    public async Task BaseAnalogType_variable_without_its_properties_is_an_analog_item_with_null_properties()
    {
        var (views, attributes) = AnalogServices(VariableTypeIds.BaseAnalogType);
        var tagId = Guid.NewGuid();

        var (_, analogItem) = await OpcUaConnection.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), tagId, KindNode, CancellationToken.None);

        Assert.Equal(new DiscoveredAnalogItem(tagId, null, null), analogItem);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.9")]
    [Trait("Requirement", "SDS-EMAP-136")]
    public async Task Data_item_of_a_non_analog_type_is_no_analog_item_and_reads_no_properties()
    {
        var (views, attributes) = KindServices(VariableTypeIds.TwoStateDiscreteType);
        attributes.Values[KindNode] = new DataValue(Variant.From(DataTypeIds.Boolean));

        var (_, analogItem) = await OpcUaConnection.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), Guid.NewGuid(), KindNode, CancellationToken.None);

        Assert.Null(analogItem);
        Assert.Empty(views.Translated);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.9")]
    [Trait("Requirement", "SDS-EMAP-136")]
    public async Task Analog_items_of_the_session_follow_its_active_tags()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var connection = CreateConnection(pipeline);
        var (views, attributes) = AnalogServices();
        connection.NamespaceUris = NamespacesWith(0);
        connection.ViewServices = views;
        connection.AttributeServices = attributes;
        connection.TypeTree = AnalogTypes;
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        tag.Address = "ns=1;s=Machine.Value";
        tag.DataType = DataType.Double;

        await connection.ApplyTagsAsync(subscription.Subscription, [tag], CancellationToken.None);
        Assert.Equal(tag.Id, Assert.Single(connection.AnalogItems).TagId);

        await connection.ApplyTagsAsync(subscription.Subscription, [], CancellationToken.None);
        Assert.Empty(connection.AnalogItems);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "SDS-EMAP-133")]
    public async Task OptionSet_data_type_gets_the_option_set_converter_with_the_names_of_its_definition()
    {
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        var dataType = new NodeId(3001u, 1);
        attributes.Values[KindNode] = new DataValue(Variant.From(dataType));
        var definition = new EnumDefinition { IsOptionSet = true, Fields = new[] { new EnumField { Value = 2, Name = "Heating" } } };
        attributes.Values[dataType] = new DataValue(new Variant(new ExtensionObject(definition, false)));

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.OptionSet, kind?.Type);
        Assert.Equal(new Dictionary<long, string> { [2] = "Heating" }, kind!.Names);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.4")]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "FDS-EMAP-04.6")]
    [Trait("Requirement", "SDS-EMAP-134")]
    public async Task Failed_value_kind_read_is_logged_at_error_and_the_tag_keeps_the_data_type_conversion()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var connection = CreateConnection(pipeline, logger: log);
        connection.NamespaceUris = NamespacesWith(0);
        connection.ViewServices = new FakeViewServices();
        connection.AttributeServices = new FailingAttributeServices();
        connection.TypeTree = AnalogTypes;
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        tag.DataType = DataType.Int32;

        await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);
        await Notify(connection, Change(tag, PipelineFactory.Good(new Variant(7), _factory.Now)));

        Assert.Single(subscription.Added);
        Assert.Equal(1, log.Count(LogLevel.Error));
        Assert.Equal(7, Assert.Single(await _factory.Publisher.NextBatchAsync()).Value);
    }

    private sealed class FailingAttributeServices : IAttributeServiceSetClientMethods
    {
        public ValueTask<ReadResponse> ReadAsync(RequestHeader? requestHeader, double maxAge, TimestampsToReturn timestampsToReturn,
            ArrayOf<ReadValueId> nodesToRead, CancellationToken ct) => throw new ServiceResultException(StatusCodes.BadCommunicationError);

        public ValueTask<HistoryReadResponse> HistoryReadAsync(RequestHeader? requestHeader, ExtensionObject historyReadDetails,
            TimestampsToReturn timestampsToReturn, bool releaseContinuationPoints, ArrayOf<HistoryReadValueId> nodesToRead,
            CancellationToken ct) => throw new NotSupportedException();

        public ValueTask<WriteResponse> WriteAsync(RequestHeader? requestHeader, ArrayOf<WriteValue> nodesToWrite, CancellationToken ct)
            => throw new NotSupportedException();

        public ValueTask<HistoryUpdateResponse> HistoryUpdateAsync(RequestHeader? requestHeader, ArrayOf<ExtensionObject> historyUpdateDetails,
            CancellationToken ct) => throw new NotSupportedException();
    }
}
