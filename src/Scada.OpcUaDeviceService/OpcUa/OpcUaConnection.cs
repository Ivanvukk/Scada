using System.Collections.Concurrent;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;
using IMonitoredItemCollection = Opc.Ua.Client.Subscriptions.MonitoredItems.IMonitoredItemCollection;
using MonitoredItemOptions = Opc.Ua.Client.Subscriptions.MonitoredItems.MonitoredItemOptions;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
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
public sealed class OpcUaConnection(
    OpcUaApplicationFactory applicationFactory,
    OpcUaUserIdentityFactory identityFactory,
    ITelemetryContext telemetry,
    TagValuePipeline pipeline,
    DeadbandFilter deadbandFilter,
    TimeProvider timeProvider,
    DiscoveryResultPublisher discoveryPublisher,
    ILogger<OpcUaConnection> logger) : ISubscriptionNotificationHandler, IOpcUaConnection
{
    // SDS-OPC-179 — Close budget of DisposeAsync
    internal static readonly TimeSpan DisposeCloseTimeout = TimeSpan.FromMilliseconds(1000);

    // SDS-OPC-265 — Silence watchdog period of 100 ms
    internal static readonly TimeSpan SilenceCheckPeriod = TimeSpan.FromMilliseconds(100);

    // SDS-OPC-186 — Scan rate above which a Warning is logged
    internal const int ScanRateWarningLimit = 500;

    // SDS-OPC-197 — Lock-free tag lookup from the notification callback
    private readonly ConcurrentDictionary<string, Tag> _tagsByItemName = new();
    // SDS-OPC-254 — Tags on the tag-error path, so a removal evicts them
    private readonly ConcurrentDictionary<string, Tag> _errorTagsByItemName = new();
    // SDS-OPC-114 — Server data types of the Output tags, by tag id
    private readonly ConcurrentDictionary<Guid, BuiltInType> _outputDataTypes = new();
    // SDS-CMP-56 — Value kinds of the monitored tags, by item name
    private readonly ConcurrentDictionary<string, ValueKind> _valueKinds = new();
    // SDS-CMP-55 — Analog items of the active tags, by item name
    private readonly ConcurrentDictionary<string, DiscoveredAnalogItem> _analogItems = new();
    private ManagedSession? _session;
    private ISubscription? _subscription;
    // SDS-OPC-258, SDS-OPC-259 — Device settings applied to every added item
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

    /// <inheritdoc />
    public event Action<DeviceState>? StateChanged;

    /// <inheritdoc />
    // SDS-OPC-42 — Completes with Disconnected on ConnectionState.Disconnected
    public Task<ConnectionEndReason> Completion => _completion.Task;

    /// <inheritdoc />
    // SDS-OPC-166 — Last server contact read without a lock
    public DateTime LastServerContact => new(Interlocked.Read(ref _lastServerContactTicks), DateTimeKind.Utc);

    /// <inheritdoc />
    // SDS-OPC-114 — Output data types read before Connected
    public IReadOnlyDictionary<Guid, BuiltInType> OutputDataTypes => _outputDataTypes;

    /// <summary>
    /// The subscription of the open session, or <c>null</c> before a connect and after a close, for the component tests.
    /// </summary>
    internal ISubscription? Subscription => _subscription;

    /// <summary>
    /// The companion part of the open session, or <c>null</c> when the profile is None or no session is open.
    /// </summary>
    internal CompanionSession? CompanionSession => _companionSession;

    /// <summary>
    /// Snapshot of the analog items of the active tags of the session.
    /// </summary>
    // SDS-CMP-55 — Analog items handed to the discovery result publisher
    internal IReadOnlyList<DiscoveredAnalogItem> AnalogItems => [.. _analogItems.Values];

    /// <summary>
    /// Namespace table of the current session, set at each connect, settable for the component tests.
    /// </summary>
    internal NamespaceTable? NamespaceUris { get; set; }

    /// <summary>
    /// View services of the current session for browse path resolution, set at each connect, settable for the component tests.
    /// </summary>
    internal IViewServiceSetClientMethods? ViewServices { get; set; }

    /// <summary>
    /// Attribute services of the current session for the value kinds, set at each connect only when the profile is not None,
    /// settable for the component tests.
    /// </summary>
    internal IAttributeServiceSetClientMethods? AttributeServices { get; set; }

    /// <summary>
    /// Type tree of the current session for the analog item test, set at each connect only when the profile is not None,
    /// settable for the component tests.
    /// </summary>
    // SDS-CMP-55 — Session type tree for the BaseAnalogType subtype test
    internal IAsyncTypeTable? TypeTree { get; set; }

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
        StartDiscovery(device);
    }

    // SDS-CMP-28, SDS-CMP-41 — Discovery on each established session, result to the publisher
    private void StartDiscovery(Device device)
    {
        if (_companionSession is not { } companionSession || Volatile.Read(ref _session) is not { } session || _subscription is not { } subscription)
        {
            return;
        }

        // SDS-CMP-29 — Subtype tests over the node cache type tree
        var discovery = new InterfaceDiscovery(companionSession.Profile, session, session, session.NodeCache.TypeTree, session.NamespaceUris);
        _ = companionSession.StartDiscovery(
            discovery,
            subscription,
            // SDS-CMP-55 — Analog items of the active tags go with each result
            (result, ct) => discoveryPublisher.PublishAsync(device.Id, result, AnalogItems, ct),
            // SDS-CMP-42 — Failed discovery logged at Error
            ex => logger.LogError(ex, "Discovery of the IMM interfaces of device {DeviceName} failed", device.Name),
            // SDS-CMP-40 — Refused watch item logged at Error
            () => OpcUaLog.ModelWatchRejected(logger, device.Name));
    }

    /// <summary>
    /// Returns the companion part of a new session, or <c>null</c> when the interface profile is None.
    /// </summary>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <returns>A new <see cref="Companion.CompanionSession"/>, or <c>null</c>.</returns>
    // SDS-CMP-04, SDS-CMP-05 — Created only when the profile is not None
    internal static CompanionSession? CreateCompanionSession(OpcUaSettings settings)
        => settings.InterfaceProfile == InterfaceProfile.None ? null : new CompanionSession(CompanionProfiles.For(settings.InterfaceProfile));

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

        _session = await builder.ConnectAsync(cancellationToken);
        // SDS-CMP-14 — Namespace table of this session for nsu= addresses
        NamespaceUris = _session.NamespaceUris;
        // SDS-CMP-20, SDS-CMP-22 — Browse path resolution over the current session
        ViewServices = _session;
        // SDS-CMP-05 — Companion part only when the profile is not None
        _companionSession = CreateCompanionSession(settings);
        // SDS-CMP-56 — Value kinds read only when the profile is not None
        AttributeServices = _companionSession is null ? null : _session;
        // SDS-CMP-55 — Analog types tested over the session type tree
        TypeTree = _companionSession is null ? null : _session.NodeCache.TypeTree;
        await ComplexTypeLoader.LoadComplexTypesAsync(_session, telemetry, logger, DeviceName, cancellationToken);
        _session.ConnectionStateChanged += OnConnectionStateChanged;

        _subscription = _session.AddSubscription(this, options => SubscriptionSettings.CreateSubscriptionOptions(options, settings));

        // SDS-OPC-69 — Reset the filter before monitored items are added
        deadbandFilter.Reset();

        foreach (var tag in tags)
        {
            await AddTagAsync(_subscription, tag, cancellationToken);
        }

        logger.LogInformation("Connected to {EndpointUrl}, monitoring {Count} tags", settings.EndpointUrl, _tagsByItemName.Count);
    }

    /// <inheritdoc />
    public Task ApplyTagsAsync(IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
        => _subscription is { } subscription ? ApplyTagsAsync(subscription, tags, cancellationToken) : Task.CompletedTask;

    /// <summary>
    /// Applies a new set of active tags to the subscription without reconnecting.
    /// </summary>
    /// <param name="subscription">Subscription of the session.</param>
    /// <param name="tags">New active tags.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-33 — Diff by Tag.Id on the existing subscription
    internal async Task ApplyTagsAsync(ISubscription subscription, IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
    {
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
            // SDS-OPC-114 — A changed tag reads its data type again
            _outputDataTypes.TryRemove(current.Id, out _);
            // SDS-CMP-56 — A changed tag reads its value kind again
            _valueKinds.TryRemove(name, out _);
            // SDS-CMP-55 — A removed or changed tag leaves the analog items
            _analogItems.TryRemove(name, out _);
            if (removed)
            {
                removedIds.Add(current.Id);
            }
        }

        // SDS-OPC-254, SDS-OPC-287 — Removed error tags are evicted, unchanged ones not re-reported
        foreach (var (name, current) in _errorTagsByItemName)
        {
            var removed = !wanted.TryGetValue(name, out var next);
            if (!removed && !IsChanged(current, next!))
            {
                wanted.Remove(name);
                continue;
            }

            _errorTagsByItemName.TryRemove(name, out _);
            // SDS-CMP-55 — A removed or changed tag leaves the analog items
            _analogItems.TryRemove(name, out _);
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
    internal async ValueTask AddTagAsync(ISubscription subscription, Tag tag, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // SDS-OPC-15, SDS-OPC-169, SDS-OPC-170, SDS-OPC-361 — Invalid tag goes to the tag-error path
        if (TagValidator.Validate(tag) is { } reason)
        {
            OpcUaLog.TagInvalid(logger, DeviceName, tag.Name, tag.Id, reason);
            PublishTagError(tag);
            return;
        }

        // SDS-OPC-186 — Warning for a scan rate above 500 ms
        if (tag.ScanRate > ScanRateWarningLimit)
        {
            OpcUaLog.ScanRateAboveLimit(logger, tag.Name, tag.ScanRate);
        }

        NodeId nodeId;
        (string ImmName, IReadOnlyList<(string? NamespaceUri, string Name)> Elements)? browsePath = null;
        // SDS-OPC-73, SDS-OPC-75 — Unparsable address is logged and sent to tag-error path
        try
        {
            if (TagAddressResolver.IsBrowsePathAddress(tag.Address))
            {
                browsePath = TagAddressResolver.ParseBrowsePathAddress(tag.Address);
                nodeId = NodeId.Null;
            }
            else
            {
                nodeId = TagAddressResolver.Resolve(tag.Address, NamespaceUris!);
            }
        }
        catch (Exception ex)
        {
            OpcUaLog.TagAddressInvalid(logger, ex, DeviceName, tag.Name, tag.Id, tag.Address);
            PublishTagError(tag);
            return;
        }

        // SDS-CMP-17, SDS-CMP-18, SDS-CMP-19 — Missing namespace URI: log, tag-error path, return
        if (nodeId.IsNull && TagAddressResolver.IsNamespaceUriAddress(tag.Address))
        {
            OpcUaLog.NamespaceUriMissing(logger, tag.Name, tag.Id, tag.Address);
            PublishTagError(tag);
            return;
        }

        if (browsePath is { } parsed)
        {
            // SDS-CMP-25 — Resolved on every add, kept only in a local
            nodeId = await NodeReader.ResolveBrowsePathAsync(ViewServices!, NamespaceUris!, parsed.ImmName, parsed.Elements, cancellationToken);
            // SDS-CMP-26, SDS-CMP-27, SDS-CMP-19 — Unresolved browse path: log, tag-error path, return
            if (nodeId.IsNull)
            {
                OpcUaLog.BrowsePathNotResolved(logger, tag.Name, tag.Id, tag.Address);
                PublishTagError(tag);
                return;
            }
        }

        await ReadOutputDataTypeAsync(tag, nodeId, cancellationToken);
        await ReadValueKindAsync(tag, nodeId, cancellationToken);

        var settings = _settings;
        // SDS-OPC-72 — Monitor the parsed NodeId
        if (subscription.TryAddMonitoredItem(ItemName(tag), nodeId, options => ItemOptions(options, tag, settings), out _))
        {
            TrackTag(tag);
        }
        else
        {
            // SDS-OPC-276, SDS-OPC-277 — Refused item is logged and goes to the tag-error path
            OpcUaLog.MonitoredItemRejected(logger, DeviceName, tag.Name, tag.Id, StatusCodes.BadMonitoredItemIdInvalid);
            PublishTagError(tag);
        }
    }

    /// <summary>
    /// Reads the DataType attribute of an Output tag's node and caches its built-in type.
    /// </summary>
    /// <param name="tag">Tag being added.</param>
    /// <param name="nodeId">Parsed tag address.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-114, SDS-OPC-187 — Output tag data type resolved over the type tree
    private async Task ReadOutputDataTypeAsync(Tag tag, NodeId nodeId, CancellationToken cancellationToken)
    {
        if (tag.TagType != TagType.Output || Volatile.Read(ref _session) is not { } session)
        {
            return;
        }

        // SDS-OPC-141 — A failed read is logged, the tag stays monitored
        try
        {
            var read = new ReadValueId { NodeId = nodeId, AttributeId = Attributes.DataType };
            var response = await session.ReadAsync(null!, 0, TimestampsToReturn.Neither, new[] { read }, cancellationToken);
            var result = response.Results[0];
            if (StatusCode.IsGood(result.StatusCode) && result.WrappedValue.TryGetValue(out NodeId dataTypeId)
                && TypeInfo.GetBuiltInType(dataTypeId, session.TypeTree) is var builtInType and not BuiltInType.Null)
            {
                _outputDataTypes[tag.Id] = builtInType;
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Reading the data type of device {DeviceName} tag {TagName} ({TagId}) failed", DeviceName, tag.Name, tag.Id);
        }
    }

    /// <summary>
    /// Reads the value kind of a tag on a device whose profile is not None and keeps it for the tag's notifications.
    /// </summary>
    /// <param name="tag">Tag being added.</param>
    /// <param name="nodeId">Node the tag monitors.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-CMP-56, SDS-CMP-47, SDS-CMP-50 — DataType and VariableType read once per add
    private async Task ReadValueKindAsync(Tag tag, NodeId nodeId, CancellationToken cancellationToken)
    {
        var name = ItemName(tag);
        _valueKinds.TryRemove(name, out _);
        _analogItems.TryRemove(name, out _);
        if (AttributeServices is not { } attributes || ViewServices is not { } views || NamespaceUris is not { } namespaceUris
            || TypeTree is not { } typeTree)
        {
            return;
        }

        // SDS-CMP-57 — Failed read logged at Error, data type conversion kept
        try
        {
            var (kind, analogItem) = await NodeReader.ReadValueKindAsync(views, attributes, typeTree, namespaceUris, tag.Id, nodeId, cancellationToken);
            if (kind is not null)
            {
                _valueKinds[name] = kind;
            }

            // SDS-CMP-55 — Analog item kept for the discovery result
            if (analogItem is not null)
            {
                _analogItems[name] = analogItem;
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Reading the value kind of device {DeviceName} tag {TagName} ({TagId}) failed", DeviceName, tag.Name, tag.Id);
        }
    }

    /// <inheritdoc />
    // SDS-OPC-107, SDS-OPC-122 — Exactly one Write service call, no retry
    public async Task<StatusCode> WriteAsync(Tag tag, Variant value, CancellationToken cancellationToken)
    {
        var session = Volatile.Read(ref _session) ?? throw new InvalidOperationException($"Device {DeviceName} has no open session.");
        NodeId nodeId;
        if (TagAddressResolver.IsBrowsePathAddress(tag.Address))
        {
            // SDS-CMP-16 — Browse path resolved from the IMM interface
            var (immName, elements) = TagAddressResolver.ParseBrowsePathAddress(tag.Address);
            nodeId = await NodeReader.ResolveBrowsePathAsync(ViewServices!, NamespaceUris!, immName, elements, cancellationToken);
        }
        else
        {
            // SDS-OPC-352, SDS-CMP-15 — Address resolved over the session namespace table
            nodeId = TagAddressResolver.Resolve(tag.Address, NamespaceUris!);
        }

        // SDS-OPC-353, SDS-CMP-16 — Unresolved address throws as with no session
        if (nodeId.IsNull)
        {
            throw new InvalidOperationException($"Device {DeviceName} tag {tag.Name} address {tag.Address} does not resolve in the current session.");
        }

        var write = new WriteValue { NodeId = nodeId, AttributeId = Attributes.Value, Value = new DataValue(value) };
        var response = await session.WriteAsync(null!, new[] { write }, cancellationToken);
        return response.Results[0];
    }

    // SDS-OPC-74, SDS-OPC-283 — Tag-error path without awaiting the confirmation
    private void PublishTagError(Tag tag)
    {
        // SDS-OPC-254 — Remember the error tag for the next tag diff
        _errorTagsByItemName[ItemName(tag)] = tag;
        _ = pipeline.PublishTagErrorAsync(tag);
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
        // SDS-OPC-68, SDS-OPC-72, SDS-OPC-158 — Value attribute, sampling interval equal to the scan rate
        options = options with { AttributeId = Attributes.Value, SamplingInterval = TimeSpan.FromMilliseconds(tag.ScanRate) };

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
        // SDS-OPC-166 — Notification is server contact
        Interlocked.Exchange(ref _lastServerContactTicks, receivedAt.Ticks);
        var changes = notification.Span;
        for (var i = 0; i < changes.Length; i++)
        {
            // SDS-OPC-138 — Each value in its own try/catch
            try
            {
                ProcessValue(changes[i].MonitoredItem?.Name, changes[i].Value, publishTime, receivedAt);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Processing value {Index} of notification {SequenceNumber} of device {DeviceName} failed", i, sequenceNumber, DeviceName);
            }
        }

        return ValueTask.CompletedTask;
    }

    // SDS-OPC-91, SDS-OPC-99 — Process, then queue for the value reader
    private void ProcessValue(string? itemName, DataValue value, DateTime publishTime, DateTime receivedAt)
    {
        if (!_tagsByItemName.TryGetValue(itemName ?? string.Empty, out var tag))
        {
            // SDS-CMP-37 — NodeVersion values go to the companion part
            _ = _companionSession?.OnDataChange(itemName);
            return;
        }

        // SDS-CMP-56 — Value kind read at add time chooses the converter
        _valueKinds.TryGetValue(itemName!, out var kind);
        var queued = pipeline.Process(tag, value, publishTime, receivedAt, kind);
        if (queued is not null)
        {
            pipeline.TryWrite(queued);
        }
    }

    /// <inheritdoc />
    // SDS-CMP-36 — Events go to the companion part without blocking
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
            if (newState is Opc.Ua.Client.Subscriptions.SubscriptionState.Created or Opc.Ua.Client.Subscriptions.SubscriptionState.Modified)
            {
                ReportRejectedItems(subscription.MonitoredItems);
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
    /// Sends every tracked tag whose monitored item the server refused to the tag-error path,
    /// and removes that monitored item from the subscription.
    /// </summary>
    /// <param name="items">Monitored items of the subscription after a create or modify.</param>
    // SDS-OPC-284, SDS-OPC-277 — Uncreated item with Bad error to tag-error path
    internal void ReportRejectedItems(IMonitoredItemCollection items)
    {
        List<uint>? rejected = null;
        foreach (var item in items.Items)
        {
            if (item.Created || item.Error is not { } error || !StatusCode.IsBad(error.StatusCode))
            {
                continue;
            }

            if (_tagsByItemName.TryRemove(item.Name, out var tag))
            {
                OpcUaLog.MonitoredItemRejected(logger, DeviceName, tag.Name, tag.Id, error.StatusCode);
                PublishTagError(tag);
                (rejected ??= []).Add(item.ClientHandle);
            }
            // SDS-CMP-40 — Server-rejected watch item logged at Error
            else if (_companionSession?.TryForgetRejectedWatch(item.Name) == true)
            {
                OpcUaLog.ModelWatchRejected(logger, DeviceName);
            }
        }

        // SDS-OPC-288 — A rejected item leaves the subscription
        foreach (var clientHandle in rejected ?? [])
        {
            items.TryRemove(clientHandle);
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
        Interlocked.Exchange(ref _watchdogStop, null)?.Cancel();
        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null)
        {
            session.ConnectionStateChanged -= OnConnectionStateChanged;
        }

        _subscription = null;
        // SDS-CMP-05 — The companion part ends with the session
        Interlocked.Exchange(ref _companionSession, null)?.End();
        _tagsByItemName.Clear();
        _errorTagsByItemName.Clear();
        _outputDataTypes.Clear();
        _valueKinds.Clear();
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
