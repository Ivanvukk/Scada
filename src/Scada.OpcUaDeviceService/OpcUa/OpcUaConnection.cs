using System.Collections.Concurrent;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;
using MonitoredItemOptions = Opc.Ua.Client.Subscriptions.MonitoredItems.MonitoredItemOptions;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Session to one OPC UA server with a subscription that monitors the device's tags.
/// Reconnection is handled by the SDK's <see cref="ManagedSession"/>.
/// </summary>
public sealed class OpcUaConnection(
    OpcUaApplicationFactory applicationFactory,
    OpcUaUserIdentityFactory identityFactory,
    ITelemetryContext telemetry,
    TagValuePipeline pipeline,
    DeadbandFilter deadbandFilter,
    TimeProvider timeProvider,
    ILogger<OpcUaConnection> logger) : ISubscriptionNotificationHandler, IOpcUaConnection
{
    // SDS-OPC-179 — Close budget of DisposeAsync
    internal static readonly TimeSpan DisposeCloseTimeout = TimeSpan.FromMilliseconds(1000);

    // SDS-OPC-197 — Lock-free tag lookup from the notification callback
    private readonly ConcurrentDictionary<string, Tag> _tagsByItemName = new();
    private ManagedSession? _session;
    private ISubscription? _subscription;
    // SDS-OPC-258, SDS-OPC-259 — Device settings applied to every added item
    private OpcUaSettings? _settings;
    private Device? _device;
    // SDS-OPC-42 — Completion of the connection
    private readonly TaskCompletionSource<ConnectionEndReason> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    public event Action<DeviceState>? StateChanged;

    /// <inheritdoc />
    // SDS-OPC-42 — Completes with Disconnected when reconnection stopped
    public Task<ConnectionEndReason> Completion => _completion.Task;

    /// <inheritdoc />
    public async Task ConnectAsync(Device device, OpcUaSettings settings, IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
    {
        // SDS-OPC-124 — Connecting as the first action
        StateChanged?.Invoke(DeviceState.Connecting);

        _settings = settings;
        _device = device;
        LogInsecureSettings();

        // SDS-OPC-62 — Identity from the injected factory after Connecting
        var identity = await identityFactory.CreateAsync(device, cancellationToken);
        var configuration = await applicationFactory.CreateAsync(settings, cancellationToken);

        var arguments = SessionArguments(device, settings);
        var builder = new ManagedSessionBuilder(configuration, telemetry)
            // SDS-OPC-37 — Endpoint, security mode, null policy
            .UseEndpoint(arguments.EndpointUrl, arguments.SecurityMode, null!)
            // SDS-OPC-39 — Session name Scada.{Device.Name}
            .WithSessionName(arguments.SessionName)
            // SDS-OPC-38 — Session timeout in milliseconds
            .WithSessionTimeout(arguments.SessionTimeout)
            // SDS-OPC-40 — Reconnect delays equal to the reconnect period
            .WithReconnectPolicy(policy => ReconnectOptions(policy, device));

        // SDS-OPC-59 — Anonymous session when the factory returns null
        if (identity is not null)
        {
            builder = builder.WithUserIdentity(identity);
        }

        _session = await builder.ConnectAsync(cancellationToken);
        _session.ConnectionStateChanged += OnConnectionStateChanged;

        _subscription = _session.AddSubscription(this, options => options with
        {
            PublishingInterval = TimeSpan.FromMilliseconds(settings.PublishingInterval),
            PublishingEnabled = true
        });

        // SDS-OPC-69 — Reset the filter before monitored items are added
        deadbandFilter.Reset();

        foreach (var tag in tags)
        {
            await AddTagAsync(_subscription, tag, cancellationToken);
        }

        logger.LogInformation("Connected to {EndpointUrl}, monitoring {Count} tags", settings.EndpointUrl, _tagsByItemName.Count);
        // SDS-OPC-125 — Connected only after subscription and items exist
        StateChanged?.Invoke(DeviceState.Connected);
    }

    /// <summary>
    /// Session builder arguments taken from the device and its settings.
    /// </summary>
    /// <param name="EndpointUrl">Endpoint URL of the server.</param>
    /// <param name="SecurityMode">Message security mode of the endpoint.</param>
    /// <param name="SessionName">Name of the session.</param>
    /// <param name="SessionTimeout">Requested session timeout.</param>
    internal readonly record struct SessionBuilderArguments(
        string EndpointUrl, MessageSecurityMode SecurityMode, string SessionName, TimeSpan SessionTimeout);

    /// <summary>
    /// Returns the session builder arguments of a device.
    /// </summary>
    /// <param name="device">Device to connect.</param>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <returns>The arguments for <see cref="ManagedSessionBuilder"/>.</returns>
    internal static SessionBuilderArguments SessionArguments(Device device, OpcUaSettings settings) => new(
        // SDS-OPC-37 — Endpoint URL and mapped security mode
        settings.EndpointUrl,
        OpcUaMapper.ToMessageSecurityMode(settings.SecurityMode),
        // SDS-OPC-39 — Session name Scada.{Device.Name}
        $"Scada.{device.Name}",
        // SDS-OPC-38 — Session timeout in milliseconds
        TimeSpan.FromMilliseconds(settings.SessionTimeout));

    /// <summary>
    /// Sets the reconnect delays of the SDK reconnect policy from the device's reconnect period.
    /// </summary>
    /// <param name="options">SDK default reconnect policy options.</param>
    /// <param name="device">Device to connect.</param>
    /// <returns>The reconnect policy options for the session.</returns>
    // SDS-OPC-40 — Initial and maximum delay equal to the reconnect period
    internal static ReconnectPolicyOptions ReconnectOptions(ReconnectPolicyOptions options, Device device) => options with
    {
        InitialDelay = TimeSpan.FromMilliseconds(device.ReconnectPeriod),
        MaxDelay = TimeSpan.FromMilliseconds(device.ReconnectPeriod)
    };

    /// <inheritdoc />
    // SDS-OPC-33 — Diff by Tag.Id on the existing subscription
    public async Task ApplyTagsAsync(IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
    {
        if (_subscription is not { } subscription)
        {
            return;
        }

        var wanted = new Dictionary<string, Tag>(tags.Count);
        foreach (var tag in tags)
        {
            wanted[ItemName(tag)] = tag;
        }

        var removedIds = new List<Guid>();
        foreach (var (name, current) in _tagsByItemName)
        {
            var removed = !wanted.TryGetValue(name, out var next);
            if (!removed && !IsChanged(current, next!))
            {
                wanted.Remove(name);
                continue;
            }

            if (subscription.MonitoredItems.TryGetMonitoredItemByName(name, out var item) && item is not null)
            {
                subscription.MonitoredItems.TryRemove(item.ClientHandle);
            }

            _tagsByItemName.TryRemove(name, out _);
            if (removed)
            {
                removedIds.Add(current.Id);
            }
        }

        // SDS-OPC-254 — Evict current values of removed tags
        pipeline.RemoveTags(removedIds);

        foreach (var tag in wanted.Values)
        {
            await AddTagAsync(subscription, tag, cancellationToken);
        }

        logger.LogInformation("Applied tag configuration, monitoring {Count} tags", _tagsByItemName.Count);
    }

    // SDS-OPC-33 — A changed tag differs in a monitored or processed property
    private static bool IsChanged(Tag current, Tag next)
        => current.Address != next.Address
            || current.ScanRate != next.ScanRate
            || current.Deadband != next.Deadband
            || current.DataType != next.DataType
            || current.TagType != next.TagType
            || current.RawMin != next.RawMin
            || current.RawMax != next.RawMax
            || current.ScaledMin != next.ScaledMin
            || current.ScaledMax != next.ScaledMax
            || current.Name != next.Name;

    /// <summary>
    /// Adds the monitored item of one tag to the subscription.
    /// </summary>
    /// <param name="subscription">Subscription of the session.</param>
    /// <param name="tag">Active tag to monitor.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-185, SDS-OPC-260 — Only routine that adds a monitored item, no tag limit
    internal ValueTask AddTagAsync(ISubscription subscription, Tag tag, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = _settings;
        if (subscription.TryAddMonitoredItem(ItemName(tag), NodeId.Parse(tag.Address), options => ItemOptions(options, tag, settings), out _))
        {
            TrackTag(tag);
        }
        else
        {
            logger.LogWarning("Could not monitor tag {TagName} at {Address}", tag.Name, tag.Address);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Sets the monitored item options of one tag from the tag and the device settings.
    /// </summary>
    /// <param name="options">Options initialized with the tag's node id.</param>
    /// <param name="tag">Active tag to monitor.</param>
    /// <param name="settings">Device settings, or <c>null</c> before a connection was made.</param>
    /// <returns>The options for the monitored item.</returns>
    internal static MonitoredItemOptions ItemOptions(MonitoredItemOptions options, Tag tag, OpcUaSettings? settings)
    {
        options = options with { SamplingInterval = TimeSpan.FromMilliseconds(tag.ScanRate) };

        // SDS-OPC-258 — Queue size only when configured
        if (settings?.QueueSize is { } queueSize)
        {
            options = options with { QueueSize = queueSize };
        }

        // SDS-OPC-259 — Overflow policy only when configured
        if (settings?.DiscardOldest is { } discardOldest)
        {
            options = options with { DiscardOldest = discardOldest };
        }

        return options;
    }

    /// <summary>
    /// Remembers a monitored tag, so its notifications reach the pipeline.
    /// </summary>
    /// <param name="tag">Tag whose monitored item was added.</param>
    internal void TrackTag(Tag tag) => _tagsByItemName[ItemName(tag)] = tag;

    private static string ItemName(Tag tag) => tag.Id.ToString();

    /// <inheritdoc />
    // SDS-OPC-197 — Returns synchronously: no I/O, no await, no lock
    public ValueTask OnDataChangeNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<DataValueChange> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
    {
        var receivedAt = timeProvider.GetUtcNow().UtcDateTime;
        var changes = notification.Span;
        for (var i = 0; i < changes.Length; i++)
        {
            // SDS-OPC-138 — Each value in its own try/catch
            try
            {
                if (!_tagsByItemName.TryGetValue(changes[i].MonitoredItem?.Name ?? string.Empty, out var tag))
                {
                    continue;
                }

                // SDS-OPC-91, SDS-OPC-99 — Process, then queue for the value reader
                var queued = pipeline.Process(tag, changes[i].Value, publishTime, receivedAt);
                if (queued is not null)
                {
                    pipeline.TryWrite(queued);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Processing value {Index} of notification {SequenceNumber} failed", i, sequenceNumber);
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask OnEventDataNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<EventNotification> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
        => ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask OnKeepAliveNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        PublishState publishStateMask)
        => ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask OnSubscriptionStateChangedAsync(ISubscription subscription, Opc.Ua.Client.Subscriptions.SubscriptionState newState,
        PublishState publishStateMask, CancellationToken ct)
    {
        logger.LogDebug("Subscription state changed to {State}", newState);
        return ValueTask.CompletedTask;
    }

    private void OnConnectionStateChanged(object? sender, ConnectionStateChangedEventArgs e)
    {
        logger.LogInformation("Connection state {Previous} -> {New}", e.PreviousState, e.NewState);
        if (e.NewState == ConnectionState.Connected)
        {
            // SDS-OPC-69 — Reset the filter on every Connected event
            deadbandFilter.Reset();
        }

        // SDS-OPC-174, SDS-OPC-175, SDS-OPC-176 — Warnings at a reconnect start
        if (e.NewState == ConnectionState.Reconnecting)
        {
            LogInsecureSettings();
        }

        StateChanged?.Invoke(OpcUaMapper.ToDeviceState(e.NewState));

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
    }

    /// <inheritdoc />
    // SDS-OPC-43, SDS-OPC-128 — Close the session, then raise Stopped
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
                logger.LogError(ex, "Closing the session failed");
            }

            await DisposeSessionAsync(session);
        }

        StateChanged?.Invoke(DeviceState.Stopped);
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
            logger.LogError(ex, "Closing the session on dispose failed");
        }

        await DisposeSessionAsync(session);
    }

    // Unsubscribes first, so closing raises no state change from the SDK.
    private ManagedSession? DetachSession()
    {
        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null)
        {
            session.ConnectionStateChanged -= OnConnectionStateChanged;
        }

        _subscription = null;
        _tagsByItemName.Clear();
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
            logger.LogError(ex, "Disposing the session failed");
        }
    }
}
