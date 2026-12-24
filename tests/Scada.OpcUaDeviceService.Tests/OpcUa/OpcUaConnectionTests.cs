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
using Scada.Messaging;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using SubscriptionState = Opc.Ua.Client.Subscriptions.SubscriptionState;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class OpcUaConnectionTests : IAsyncDisposable
{
    private readonly PipelineFactory _factory = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddLogging().BuildServiceProvider();

    private OpcUaConnection CreateConnection(TagValuePipeline pipeline, ICredentialProvider? credentials = null,
        ILogger<OpcUaConnection>? logger = null, TimeProvider? time = null)
    {
        var telemetry = new ServiceProviderTelemetryContext(_services);
        var environment = new HostingEnvironment { ContentRootPath = Path.GetTempPath() };
        var applicationFactory = new OpcUaApplicationFactory(environment, Options.Create(new OpcUaOptions()), telemetry, _factory.Time);
        return new OpcUaConnection(applicationFactory, new OpcUaUserIdentityFactory(credentials ?? new FakeCredentialProvider()), telemetry,
            pipeline, _factory.Filter, time ?? _factory.Time,
            (_, _, _, _, _) => ValueTask.CompletedTask,
            (_, _) => ValueTask.CompletedTask,
            (_, _) => ValueTask.CompletedTask,
            logger ?? NullLogger<OpcUaConnection>.Instance);
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private ValueTask Notify(OpcUaConnection connection, params DataValueChange[] changes)
        => connection.OnDataChangeNotificationAsync(null!, 1, _factory.Now, changes, default, []);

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
    [Trait("Requirement", "SDS-OPC-376")]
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
    [Theory]
    [InlineData(SubscriptionState.Created, 1)]
    [InlineData(SubscriptionState.Modified, 1)]
    [InlineData(SubscriptionState.Opened, 0)]
    [InlineData(SubscriptionState.Error, 0)]
    [InlineData(SubscriptionState.Deleted, 0)]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "SDS-OPC-284")]
    public void Rejected_items_are_reported_only_when_the_subscription_is_created_or_modified(SubscriptionState state, int reported)
    {
        Assert.Equal(reported == 1, OpcUaConnection.ReportsRejectedItems(state));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "SDS-OPC-166")]
    [Trait("Requirement", "SDS-OPC-173")]
    [Trait("Requirement", "SDS-OPC-372")]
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
        StartWatchdog(connection, TimeSpan.FromMilliseconds(2000));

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
        StartWatchdog(connection, TimeSpan.FromMilliseconds(2000));
        connection.RaiseState(DeviceState.Connecting);

        await AdvanceAsync(TimeSpan.FromMilliseconds(5000));

        Assert.False(connection.Completion.IsCompleted);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-23.7")]
    [Trait("Requirement", "SDS-OPC-265")]
    [Trait("Requirement", "SDS-OPC-379")]
    public async Task Close_ends_the_silence_watchdog()
    {
        var connection = CreateConnection(_factory.Create());
        connection.RaiseState(DeviceState.Connected);
        StartWatchdog(connection, TimeSpan.FromMilliseconds(2000));

        await connection.CloseAsync(CancellationToken.None);
        connection.RaiseState(DeviceState.Connected);
        await AdvanceAsync(TimeSpan.FromMilliseconds(5000));

        Assert.False(connection.Completion.IsCompleted);
    }

    // Without a synchronization context, each watchdog tick runs inline in the fake time advance.
    private static void StartWatchdog(OpcUaConnection connection, TimeSpan silenceLimit)
        => WithoutSynchronizationContext(() => connection.StartSilenceWatchdog(silenceLimit));

    private Task AdvanceAsync(TimeSpan duration)
    {
        WithoutSynchronizationContext(() =>
        {
            for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += OpcUaConnection.SilenceCheckPeriod)
            {
                _factory.Time.Advance(OpcUaConnection.SilenceCheckPeriod);
            }
        });
        return Task.CompletedTask;
    }

    private static void WithoutSynchronizationContext(Action action)
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            action();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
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
            SubscriptionSettings.RequestedKeepAliveInterval(requestedPublishingInterval));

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
    [Trait("Requirement", "FDS-EMAP-11.3")]
    [Trait("Requirement", "FDS-CMP-11.4")]
    [Trait("Requirement", "FDS-CMP-11.5")]
    [Trait("Requirement", "SDS-CMP-05")]
    [Trait("Requirement", "SDS-CMP-06")]
    [Trait("Requirement", "SDS-CMP-04")]
    [Trait("Requirement", "SDS-CMP-118")]
    public void Euromap_session_is_created_only_for_the_euromap77_profile()
    {
        var created = Create(new OpcUaSettings { InterfaceProfile = InterfaceProfile.Euromap77 });
        Assert.Same(CompanionProfiles.For(InterfaceProfile.Euromap77), created?.Profile);
        Assert.Null(Create(new OpcUaSettings { InterfaceProfile = InterfaceProfile.None }));
        Assert.Null(Create(new OpcUaSettings()));

        static CompanionSession? Create(OpcUaSettings settings) => OpcUaConnection.CreateCompanionSession(settings,
            profile => new InterfaceDiscovery(profile, new FakeViewServices(), new FakeAttributeServices(), new FakeAsyncTypeTable(new TypeTable(new NamespaceTable())),
                new TypeTable(new NamespaceTable()), new NamespaceTable(), NullLogger.Instance, "IMM_1"),
            (_, _) => ValueTask.CompletedTask, (_, _) => ValueTask.CompletedTask, (_, _) => ValueTask.CompletedTask,
            new FakeNodeCache(new TypeTable(new NamespaceTable())).Cache,
            new NamespaceTable(), NullLogger.Instance, Guid.Empty, "IMM_1", () => { });
    }

    [Fact]
    [Trait("Requirement", "SDS-CMP-227")]
    public async Task Missing_facet_is_null_without_a_companion_session()
    {
        await using var connection = CreateConnection(_factory.Create());

        Assert.Null(((IOpcUaConnection)connection).MissingFacet([Scada.OpcUaDeviceService.OpcUa.Euromap.EuromapIds.Jobs]));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    [Trait("Requirement", "FDS-CMP-03.20")]
    [Trait("Requirement", "FDS-CMP-03.21")]
    [Trait("Requirement", "SDS-CMP-176")]
    public async Task Failed_first_discovery_ends_the_connection_only_with_reconnect_on_failed_discovery_on(bool reconnect, int failures)
    {
        var calls = 0;
        var namespaces = new NamespaceTable();
        namespaces.GetIndexOrAppend(DiIds.DiNamespace);
        var views = new FakeViewServices { BrowseFailure = new ServiceResultException(StatusCodes.BadCommunicationError) };
        var session = OpcUaConnection.CreateCompanionSession(
            new OpcUaSettings { InterfaceProfile = InterfaceProfile.Euromap77, ReconnectOnFailedDiscovery = reconnect },
            profile => new InterfaceDiscovery(profile, views, new FakeAttributeServices(), new FakeAsyncTypeTable(new TypeTable(namespaces)),
                new TypeTable(namespaces), namespaces, NullLogger.Instance, "IMM_1"),
            (_, _) => ValueTask.CompletedTask, (_, _) => ValueTask.CompletedTask, (_, _) => ValueTask.CompletedTask,
            new FakeNodeCache(new TypeTable(namespaces)).Cache,
            namespaces, NullLogger.Instance, Guid.Empty, "IMM_1", () => Interlocked.Increment(ref calls));

        await session!.StartDiscovery(new RecordingSubscription().Subscription);

        Assert.Equal(failures, Volatile.Read(ref calls));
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
    [Trait("Requirement", "FDS-CMP-09.1")]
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
}
