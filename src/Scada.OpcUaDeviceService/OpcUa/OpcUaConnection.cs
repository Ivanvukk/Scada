using System.Collections.ObjectModel;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;
using IMonitoredItemCollection = Opc.Ua.Client.Subscriptions.MonitoredItems.IMonitoredItemCollection;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using AlarmRecord = Scada.EventStore.AlarmRecord;
using EventRecord = Scada.EventStore.EventRecord;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Session to one OPC UA server with a subscription that monitors the device's tags.
/// The worker starts a new connection after the connection ends.
/// </summary>
internal sealed class OpcUaConnection(
    OpcUaApplicationFactory applicationFactory,
    OpcUaUserIdentityFactory identityFactory,
    ITelemetryContext telemetry,
    TagValuePipeline pipeline,
    DeadbandFilter deadbandFilter,
    TimeProvider timeProvider,
    // SDS-OPC-376 — Discovery results go to a delegate
    PublishDiscoveryResult publishDiscoveryResult,
    // SDS-CMP-137 — Event records go to a delegate
    PublishEvent publishEvent,
    // SDS-CMP-201 — Alarm change records go to a delegate
    PublishAlarm publishAlarm,
    ILogger<OpcUaConnection> logger) : ISubscriptionNotificationHandler, IOpcUaConnection
{
    // SDS-OPC-179 — Close budget of DisposeAsync
    internal static readonly TimeSpan DisposeCloseTimeout = TimeSpan.FromMilliseconds(1000);

    // SDS-OPC-265 — Silence watchdog period of 100 ms
    internal static readonly TimeSpan SilenceCheckPeriod = TimeSpan.FromMilliseconds(100);

    private ManagedSession? _session;
    private ISubscription? _subscription;
    private OpcUaSettings? _settings;
    private Device? _device;
    // SDS-OPC-42 — Completion of the connection
    private readonly TaskCompletionSource<ConnectionEndReason> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    // SDS-OPC-166 — UTC ticks of the last server contact
    private long _lastServerContactTicks;
    // SDS-OPC-265 — Whether the connection is in device state Connected
    private volatile bool _connected;
    private CancellationTokenSource? _watchdogStop;
    // SDS-CMP-05 — Companion part of the current session
    private CompanionSession? _companionSession;
    // SDS-OPC-369, SDS-OPC-372, SDS-OPC-373 — Monitored tags of the session, set only by connect
    private MonitoredTags? _tags;

    /// <inheritdoc />
    public event Action<DeviceState>? StateChanged;

    /// <inheritdoc />
    // SDS-OPC-42 — Completes with Disconnected on ConnectionState.Disconnected
    public Task<ConnectionEndReason> Completion => _completion.Task;

    /// <inheritdoc />
    // SDS-OPC-166 — Last server contact read without a lock
    public DateTime LastServerContact => new(Interlocked.Read(ref _lastServerContactTicks), DateTimeKind.Utc);

    /// <inheritdoc />
    // SDS-OPC-114, SDS-OPC-372 — Output data types of the session's monitored tags
    public IReadOnlyDictionary<Guid, BuiltInType> OutputDataTypes => Volatile.Read(ref _tags)?.OutputDataTypes ?? ReadOnlyDictionary<Guid, BuiltInType>.Empty;

    /// <inheritdoc />
    // SDS-CMP-72 — Session for the method call
    public ISession? Session => Volatile.Read(ref _session);

    /// <summary>
    /// The subscription of the open session, or <c>null</c> before a connect and after a close, for the component tests.
    /// </summary>
    internal ISubscription? Subscription => _subscription;

    /// <summary>
    /// The companion part of the open session, or <c>null</c> when the profile is None or no session is open.
    /// </summary>
    internal CompanionSession? CompanionSession => _companionSession;

    /// <inheritdoc />
    // SDS-CMP-227 — Forwarded to the companion session, null without one
    ProfileFacet? IOpcUaConnection.MissingFacet(IReadOnlyList<(string? NamespaceUri, string Name)> objectPath)
        => Volatile.Read(ref _companionSession)?.MissingFacet(objectPath);

    private string DeviceName => _device?.Name ?? string.Empty;

    private string EndpointUrl => _settings?.EndpointUrl ?? string.Empty;

    /// <inheritdoc />
    public async Task ConnectAsync(Device device, OpcUaSettings settings, IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
    {
        // SDS-OPC-124 — Connecting as the first action
        RaiseState(DeviceState.Connecting);

        _settings = settings;
        _device = device;
        // SDS-OPC-139 — Attempt start
        OpcUaLog.ConnectionEvent(logger, device.Name, settings.EndpointUrl, "AttemptStarted");
        // SDS-OPC-174, SDS-OPC-175, SDS-OPC-176 — Insecure setting warnings only at attempt start
        LogInsecureSettings();

        try
        {
            await ConnectSessionAsync(device, settings, tags, cancellationToken);
        }
        // SDS-OPC-139 — Failed attempt outcome, the exception propagates unchanged
        catch (Exception ex) when (LogAttemptFailed(ex))
        {
            throw;
        }

        // SDS-OPC-139 — Successful attempt outcome
        OpcUaLog.ConnectionEvent(logger, device.Name, settings.EndpointUrl, "Connected");
        // SDS-OPC-125 — Connected only after subscription and items exist
        RaiseState(DeviceState.Connected);
        // SDS-OPC-265 — Watch for server silence while Connected
        StartSilenceWatchdog(TimeSpan.FromMilliseconds(settings.SilenceLimit));
        StartDiscovery();
    }

    // SDS-CMP-28, SDS-CMP-41 — Discovery on each established session, result to the publisher
    private void StartDiscovery()
    {
        if (_companionSession is { } companionSession && _subscription is { } subscription)
        {
            _ = companionSession.StartDiscovery(subscription);
        }
    }

    /// <summary>
    /// Returns the companion part of a new session, or <c>null</c> when the interface profile is None.
    /// </summary>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <param name="createDiscovery">Creates the discovery of the session for the companion profile.</param>
    /// <param name="publish">Publishes a completed discovery result.</param>
    /// <param name="publishEvent">Hands one event record to the event queue of the device.</param>
    /// <param name="publishAlarm">Hands one alarm change record to the alarm queue of the device.</param>
    /// <param name="nodeCache">Node cache of the session.</param>
    /// <param name="namespaceUris">Namespace table of the session.</param>
    /// <param name="logger">Logger of the companion part.</param>
    /// <param name="deviceId">Id of the served device.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="onFailed">Ends the connection after a failed condition refresh, or after a failed first discovery
    /// when Reconnect on failed discovery is on.</param>
    /// <returns>A new <see cref="Companion.CompanionSession"/>, or <c>null</c>.</returns>
    // SDS-CMP-04, SDS-CMP-05, SDS-CMP-118, SDS-CMP-176 — Created only when the profile is not None
    internal static CompanionSession? CreateCompanionSession(OpcUaSettings settings, Func<CompanionProfile, InterfaceDiscovery> createDiscovery,
        Func<DiscoveryResult, CancellationToken, ValueTask> publish, Func<EventRecord, CancellationToken, ValueTask> publishEvent,
        Func<AlarmRecord, CancellationToken, ValueTask> publishAlarm, INodeCache nodeCache, NamespaceTable namespaceUris, ILogger logger, Guid deviceId, string deviceName, Action onFailed)
    {
        if (settings.InterfaceProfile == InterfaceProfile.None)
        {
            return null;
        }

        var profile = CompanionProfiles.For(settings.InterfaceProfile);
        return new CompanionSession(profile, createDiscovery(profile), publish, publishEvent, publishAlarm, nodeCache, namespaceUris, logger, deviceId,
            deviceName, onFailed, settings.ReconnectOnFailedDiscovery);
    }

    private bool LogAttemptFailed(Exception exception)
    {
        OpcUaLog.ConnectionEvent(logger, DeviceName, EndpointUrl, $"Failed: {exception.GetType().Name}");
        return false;
    }

    // SDS-OPC-66, SDS-OPC-328 — New session, new subscription, every active tag through AddTagAsync
    private async Task ConnectSessionAsync(Device device, OpcUaSettings settings, IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
    {

        // SDS-OPC-62 — Identity from the injected factory after Connecting
        var identity = await identityFactory.CreateAsync(device, cancellationToken);
        var configuration = await applicationFactory.CreateAsync(settings, cancellationToken);

        var arguments = SubscriptionSettings.SessionArguments(device, settings);
        var builder = new ManagedSessionBuilder(configuration, telemetry)
            // SDS-OPC-37, SDS-EMAP-10 — Endpoint, security mode, configured or null policy
            .UseEndpoint(arguments.EndpointUrl, arguments.SecurityMode, arguments.SecurityPolicyUri!)
            // SDS-OPC-39 — Session name Scada.{Device.Name}
            .WithSessionName(arguments.SessionName)
            // SDS-OPC-38 — Session timeout in milliseconds
            .WithSessionTimeout(arguments.SessionTimeout)
            // SDS-OPC-306 — Host name check on
            .WithCheckDomain(arguments.CheckDomain)
            // SDS-OPC-309 — One attempt, the SDK never reconnects on its own
            .WithReconnectPolicy(NoRetryReconnectPolicy.Instance);

        // SDS-OPC-59 — Anonymous session when the factory returns null
        if (identity is not null)
        {
            builder = builder.WithUserIdentity(identity);
        }

        var session = await builder.ConnectAsync(cancellationToken);
        _session = session;
        // SDS-OPC-369, SDS-CMP-14, SDS-CMP-56 — Monitored tags over this session, value kinds unless profile None
        var monitoredTags = new MonitoredTags(session.NamespaceUris, session, session, session.NodeCache.TypeTree,
            settings.InterfaceProfile != InterfaceProfile.None, settings, DeviceName, pipeline, ForwardToCompanion, logger);
        Volatile.Write(ref _tags, monitoredTags);
        // SDS-CMP-05, SDS-CMP-118 — Companion part only when the profile is not None
        _companionSession = CreateCompanionSession(settings,
            // SDS-CMP-29, SDS-CMP-163, SDS-CMP-170 — Type trees, and the logger for unreadable variables
            profile => new InterfaceDiscovery(profile, session, session, session.NodeCache.TypeTree, session.TypeTree, session.NamespaceUris,
                logger, device.Name),
            // SDS-CMP-55, SDS-CMP-121 — Profile and analog items go with each result
            (result, ct) => publishDiscoveryResult(device.Id, settings.InterfaceProfile, result, monitoredTags.AnalogItems, ct),
            // SDS-CMP-137 — Event records to the event delegate
            (record, ct) => publishEvent(record, ct),
            // SDS-CMP-201 — Alarm change records to the alarm delegate
            (record, ct) => publishAlarm(record, ct),
            session.NodeCache, session.NamespaceUris, logger, device.Id, device.Name,
            // SDS-CMP-131 — Failed ConditionRefresh ends the connection as lost
            () => _completion.TrySetResult(ConnectionEndReason.Disconnected));
        await ComplexTypeLoader.LoadComplexTypesAsync(_session, telemetry, logger, DeviceName, cancellationToken);
        _session.ConnectionStateChanged += OnConnectionStateChanged;

        _subscription = _session.AddSubscription(this, options => SubscriptionSettings.CreateSubscriptionOptions(options, settings));

        // SDS-OPC-69 — Reset the filter before monitored items are added
        deadbandFilter.Reset();

        foreach (var tag in tags)
        {
            await monitoredTags.AddTagAsync(_subscription, tag, cancellationToken);
        }

        logger.LogInformation("Connected to {EndpointUrl}, monitoring {Count} tags", settings.EndpointUrl, monitoredTags.Count);
    }

    /// <inheritdoc />
    // SDS-OPC-372 — Tag changes delegated to the session's monitored tags
    public Task ApplyTagsAsync(IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
        => _subscription is { } subscription && Volatile.Read(ref _tags) is { } monitoredTags
            ? monitoredTags.ApplyTagsAsync(subscription, tags, cancellationToken)
            : Task.CompletedTask;

    /// <inheritdoc />
    // SDS-OPC-107, SDS-OPC-122 — Exactly one Write service call, no retry
    public async Task<StatusCode> WriteAsync(Tag tag, Variant value, CancellationToken cancellationToken)
    {
        var session = Volatile.Read(ref _session) ?? throw new InvalidOperationException($"Device {DeviceName} has no open session.");
        // SDS-OPC-377, SDS-CMP-110, SDS-OPC-353 — Stored NodeId only, none throws as with no session
        if (Volatile.Read(ref _tags) is not { } tags || !tags.TryGetNodeId(tag.Id, out var nodeId))
        {
            throw new InvalidOperationException($"Device {DeviceName} tag {tag.Name} address {tag.Address} does not resolve in the current session.");
        }

        var write = new WriteValue { NodeId = nodeId, AttributeId = Attributes.Value, Value = new DataValue(value) };
        var response = await session.WriteAsync(null!, new[] { write }, cancellationToken);
        return response.Results[0];
    }

    /// <inheritdoc />
    // SDS-OPC-197 — Returns synchronously: no I/O, no await, no lock
    public ValueTask OnDataChangeNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<DataValueChange> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
    {
        var receivedAt = timeProvider.GetUtcNow().UtcDateTime;
        // SDS-OPC-166 — Notification is server contact
        Interlocked.Exchange(ref _lastServerContactTicks, receivedAt.Ticks);
        // SDS-OPC-372 — Tag values handled by the session's monitored tags
        Volatile.Read(ref _tags)?.ProcessValues(notification.Span, sequenceNumber, publishTime, receivedAt);
        return ValueTask.CompletedTask;
    }

    // SDS-CMP-37 — NodeVersion values go to the companion part
    private void ForwardToCompanion(string? itemName) => _ = _companionSession?.OnDataChange(itemName);

    /// <inheritdoc />
    // SDS-CMP-36, SDS-CMP-177 — Events go to the companion part without blocking
    public ValueTask OnEventDataNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<EventNotification> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
    {
        var events = notification.Span;
        for (var i = 0; i < events.Length; i++)
        {
            // SDS-OPC-141 — SDK callback never throws, failures are logged
            try
            {
                _ = _companionSession?.OnEvent(events[i].MonitoredItem?.Name, events[i].Fields);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Processing event {Index} of notification {SequenceNumber} of device {DeviceName} failed", i, sequenceNumber, DeviceName);
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    // SDS-OPC-166 — Keep-alive is server contact
    public ValueTask OnKeepAliveNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        PublishState publishStateMask)
    {
        Interlocked.Exchange(ref _lastServerContactTicks, timeProvider.GetUtcNow().UtcDateTime.Ticks);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask OnSubscriptionStateChangedAsync(ISubscription subscription, Opc.Ua.Client.Subscriptions.SubscriptionState newState,
        PublishState publishStateMask, CancellationToken ct)
    {
        logger.LogDebug("Subscription state changed to {State}", newState);
        // SDS-OPC-141 — SDK callback never throws, failures are logged
        try
        {
            if (ReportsRejectedItems(newState))
            {
                ReportRejectedItems(subscription.MonitoredItems);
                // SDS-CMP-69, SDS-CMP-127, SDS-CMP-136 — Event items checked after each apply
                _companionSession?.CheckEventItems();
            }

            if (newState == Opc.Ua.Client.Subscriptions.SubscriptionState.Created && _settings is { } settings)
            {
                CheckKeepAliveInterval(subscription.CurrentKeepAliveCount, subscription.CurrentPublishingInterval,
                    SubscriptionSettings.RequestedKeepAliveInterval(settings.PublishingInterval));
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Handling subscription state {State} of device {DeviceName} failed", newState, DeviceName);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Reports whether the rejected monitored items are reported for a subscription state.
    /// </summary>
    /// <param name="state">New state of the subscription.</param>
    /// <returns><c>true</c> when the subscription was created or modified.</returns>
    // SDS-OPC-284 — Rejected items reported after a create or modify
    internal static bool ReportsRejectedItems(Opc.Ua.Client.Subscriptions.SubscriptionState state)
        => state is Opc.Ua.Client.Subscriptions.SubscriptionState.Created or Opc.Ua.Client.Subscriptions.SubscriptionState.Modified;

    /// <summary>
    /// Sends the rejected tag items to the tag-error path and logs every rejected watch item of the companion part.
    /// </summary>
    /// <param name="items">Monitored items of the subscription after a create or modify.</param>
    // SDS-OPC-284, SDS-OPC-372 — Rejected tag items handled by the monitored tags
    private void ReportRejectedItems(IMonitoredItemCollection items)
    {
        Volatile.Read(ref _tags)?.ReportRejectedItems(items);
        foreach (var item in items.Items)
        {
            if (item.Created || item.Error is not { } error || !StatusCode.IsBad(error.StatusCode))
            {
                continue;
            }

            // SDS-CMP-40 — Server-rejected watch item logged at Error
            if (_companionSession?.TryForgetRejectedWatch(item.Name) == true)
            {
                OpcUaLog.ModelWatchRejected(logger, DeviceName);
            }
        }
    }

    /// <summary>
    /// Logs a Warning when the revised keep-alive interval is above the requested one.
    /// </summary>
    /// <param name="keepAliveCount">Keep-alive count revised by the server.</param>
    /// <param name="publishingInterval">Publishing interval revised by the server.</param>
    /// <param name="requestedKeepAliveInterval">Keep-alive interval the service requested.</param>
    // SDS-OPC-286 — Warning when the revised keep-alive interval exceeds the requested one
    internal void CheckKeepAliveInterval(uint keepAliveCount, TimeSpan publishingInterval, TimeSpan requestedKeepAliveInterval)
    {
        var keepAliveInterval = publishingInterval * keepAliveCount;
        if (keepAliveInterval > requestedKeepAliveInterval)
        {
            OpcUaLog.KeepAliveIntervalRevised(logger, DeviceName, keepAliveInterval.TotalMilliseconds);
        }
    }

    /// <summary>
    /// Handles an SDK connection-state change of the session.
    /// </summary>
    /// <param name="sender">Session that raised the change.</param>
    /// <param name="e">Previous and new connection state.</param>
    internal void OnConnectionStateChanged(object? sender, ConnectionStateChangedEventArgs e)
    {
        // SDS-OPC-139 — SDK connection-state change
        OpcUaLog.ConnectionEvent(logger, DeviceName, EndpointUrl, e.NewState.ToString());
        if (e.NewState == ConnectionState.Connected)
        {
            // SDS-OPC-69 — Reset the filter on every Connected event
            deadbandFilter.Reset();
        }

        RaiseState(OpcUaMapper.ToDeviceState(e.NewState));

        // SDS-OPC-42 — Reconnection stopped completes Completion
        if (e.NewState == ConnectionState.Disconnected)
        {
            _completion.TrySetResult(ConnectionEndReason.Disconnected);
        }
    }

    /// <summary>
    /// Logs a warning for each insecure setting of the device.
    /// </summary>
    // SDS-OPC-174, SDS-OPC-175, SDS-OPC-176 — Insecure setting warnings at attempt start
    internal void LogInsecureSettings()
    {
        if (_device is not { } device || _settings is not { } settings)
        {
            return;
        }

        if (settings.AutoAcceptUntrustedCertificates)
        {
            OpcUaLog.AutoAcceptOn(logger, device.Name);
        }

        if (settings.SecurityMode == OpcUaSecurityMode.None)
        {
            OpcUaLog.SecurityModeNone(logger, device.Name);

            if (device.Authentication == DeviceAuthentication.UserName)
            {
                OpcUaLog.UserNameWithoutSecurity(logger, device.Name);
            }
        }

        // SDS-EMAP-12 — Basic256 warning at attempt start
        if (settings.SecurityPolicy == OpcUaSecurityPolicy.Basic256)
        {
            OpcUaLog.Basic256Set(logger, device.Name);
        }
    }

    /// <summary>
    /// Raises a state change and tracks the Connected state for the silence watchdog.
    /// </summary>
    /// <param name="state">New device state.</param>
    internal void RaiseState(DeviceState state)
    {
        if (state == DeviceState.Connected)
        {
            // SDS-OPC-173 — Connected raises the last server contact
            RaiseLastServerContact(timeProvider.GetUtcNow().UtcDateTime);
        }

        _connected = state == DeviceState.Connected;
        StateChanged?.Invoke(state);
    }

    // SDS-OPC-173 — Raise the last server contact only to a later time
    private void RaiseLastServerContact(DateTime time)
    {
        var ticks = time.Ticks;
        var current = Interlocked.Read(ref _lastServerContactTicks);
        while (ticks > current)
        {
            var seen = Interlocked.CompareExchange(ref _lastServerContactTicks, ticks, current);
            if (seen == current)
            {
                return;
            }

            current = seen;
        }
    }

    /// <summary>
    /// Starts the watchdog that completes <see cref="Completion"/> with <see cref="ConnectionEndReason.ServerSilent"/>
    /// once the last server contact is <paramref name="silenceLimit"/> old while Connected.
    /// </summary>
    /// <param name="silenceLimit">Silence limit of the device.</param>
    internal void StartSilenceWatchdog(TimeSpan silenceLimit)
    {
        var stop = new CancellationTokenSource();
        Interlocked.Exchange(ref _watchdogStop, stop)?.Cancel();
        _ = RunSilenceWatchdogAsync(silenceLimit, stop.Token);
    }

    // SDS-OPC-265 — 100 ms timer completes ServerSilent after the silence limit
    private async Task RunSilenceWatchdogAsync(TimeSpan silenceLimit, CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(SilenceCheckPeriod, timeProvider);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (_connected && timeProvider.GetUtcNow().UtcDateTime - LastServerContact >= silenceLimit)
                {
                    OpcUaLog.ConnectionEvent(logger, DeviceName, EndpointUrl, "ServerSilent");
                    _completion.TrySetResult(ConnectionEndReason.ServerSilent);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The connection was closed or disposed, so the watchdog ends.
        }
    }

    /// <inheritdoc />
    // SDS-OPC-43, SDS-OPC-263 — Close the session, then raise Stopped as the only member
    public async Task CloseAsync(CancellationToken cancellationToken)
    {
        var session = DetachSession();
        if (session is not null)
        {
            // SDS-OPC-136, SDS-OPC-137 — Log a close failure at Error, never rethrow
            try
            {
                await session.CloseAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Closing the session of device {DeviceName} failed", DeviceName);
            }

            await DisposeSessionAsync(session);
        }

        RaiseState(DeviceState.Stopped);
    }

    /// <inheritdoc />
    // SDS-OPC-179 — Close within 1000 ms, dispose, raise no StateChanged
    public async ValueTask DisposeAsync()
    {
        var session = DetachSession();
        if (session is null)
        {
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(DisposeCloseTimeout, timeProvider);
            await session.CloseAsync(timeout.Token).WaitAsync(DisposeCloseTimeout, timeProvider);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Closing the session of device {DeviceName} on dispose failed", DeviceName);
        }

        await DisposeSessionAsync(session);
    }

    // Unsubscribes first, so closing raises no state change from the SDK.
    private ManagedSession? DetachSession()
    {
        // SDS-OPC-265 — The watchdog ends with the session
        _connected = false;
        // SDS-OPC-379 — The watchdog stop source is disposed with the session
        if (Interlocked.Exchange(ref _watchdogStop, null) is { } watchdogStop)
        {
            watchdogStop.Cancel();
            watchdogStop.Dispose();
        }

        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null)
        {
            session.ConnectionStateChanged -= OnConnectionStateChanged;
        }

        _subscription = null;
        // SDS-CMP-05 — The companion part ends with the session
        Interlocked.Exchange(ref _companionSession, null)?.End();
        // SDS-OPC-369 — The monitored tags end with the session
        Volatile.Write(ref _tags, null);
        return session;
    }

    private async ValueTask DisposeSessionAsync(ManagedSession session)
    {
        try
        {
            await session.DisposeAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Disposing the session of device {DeviceName} failed", DeviceName);
        }
    }
}
