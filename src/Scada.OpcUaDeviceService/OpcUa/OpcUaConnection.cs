using System.Collections.Concurrent;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.ComplexTypes;
using Opc.Ua.Client.Subscriptions;
using IMonitoredItemCollection = Opc.Ua.Client.Subscriptions.MonitoredItems.IMonitoredItemCollection;
using MonitoredItemOptions = Opc.Ua.Client.Subscriptions.MonitoredItems.MonitoredItemOptions;
using SubscriptionOptions = Opc.Ua.Client.Subscriptions.SubscriptionOptions;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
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
    // SDS-EMAP-41 — Value kinds of the monitored tags, by item name
    private readonly ConcurrentDictionary<string, ValueKind> _valueKinds = new();
    // SDS-EMAP-136 — Analog items of the active tags, by item name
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
    // SDS-EMAP-02 — EUROMAP 77 part of the current session
    private EuromapSession? _euromapSession;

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
    /// The EUROMAP 77 part of the open session, or <c>null</c> when the profile is not EUROMAP 77 or no session is open.
    /// </summary>
    internal EuromapSession? EuromapSession => _euromapSession;

    /// <summary>
    /// Snapshot of the analog items of the active tags of the session.
    /// </summary>
    // SDS-EMAP-136 — Analog items handed to the discovery result publisher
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
    /// Attribute services of the current session for the EUROMAP 77 value kinds, set at each connect only for profile EUROMAP 77,
    /// settable for the component tests.
    /// </summary>
    internal IAttributeServiceSetClientMethods? AttributeServices { get; set; }

    /// <summary>
    /// Type tree of the current session for the analog item test, set at each connect only for profile EUROMAP 77,
    /// settable for the component tests.
    /// </summary>
    // SDS-EMAP-136 — Session type tree for the BaseAnalogType subtype test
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

    // SDS-EMAP-22, SDS-EMAP-31 — Discovery on each established session, result to the publisher
    private void StartDiscovery(Device device)
    {
        if (_euromapSession is not { } euromapSession || Volatile.Read(ref _session) is not { } session || _subscription is not { } subscription)
        {
            return;
        }

        // SDS-EMAP-119 — Subtype tests over the node cache type tree
        var discovery = new ImmDiscovery(session, session, session.NodeCache.TypeTree, session.NamespaceUris);
        _ = euromapSession.StartDiscovery(
            discovery,
            subscription,
            // SDS-EMAP-136 — Analog items of the active tags go with each result
            (result, ct) => discoveryPublisher.PublishAsync(device.Id, result, AnalogItems, ct),
            // SDS-EMAP-124 — Failed discovery logged at Error
            ex => logger.LogError(ex, "Discovery of the IMM interfaces of device {DeviceName} failed", device.Name),
            // SDS-EMAP-127 — Refused watch item logged at Error
            () => OpcUaLog.ModelWatchRejected(logger, device.Name));
    }

    /// <summary>
    /// Returns the EUROMAP 77 part of a new session, or <c>null</c> when the interface profile is not EUROMAP 77.
    /// </summary>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <returns>A new <see cref="Euromap.EuromapSession"/>, or <c>null</c>.</returns>
    // SDS-EMAP-02 — Created only when the profile is Euromap77
    internal static EuromapSession? CreateEuromapSession(OpcUaSettings settings)
        => settings.InterfaceProfile == InterfaceProfile.Euromap77 ? new EuromapSession() : null;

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

        var arguments = SessionArguments(device, settings);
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
        // SDS-EMAP-14 — Namespace table of this session for nsu= addresses
        NamespaceUris = _session.NamespaceUris;
        // SDS-EMAP-18, SDS-EMAP-112 — Browse path resolution over the current session
        ViewServices = _session;
        // SDS-EMAP-02 — EUROMAP 77 part only for profile Euromap77
        _euromapSession = CreateEuromapSession(settings);
        // SDS-EMAP-41 — Value kinds are read only for profile Euromap77
        AttributeServices = _euromapSession is null ? null : _session;
        // SDS-EMAP-136 — Analog types tested over the session type tree
        TypeTree = _euromapSession is null ? null : _session.NodeCache.TypeTree;
        await LoadComplexTypesAsync(_session, cancellationToken);
        _session.ConnectionStateChanged += OnConnectionStateChanged;

        _subscription = _session.AddSubscription(this, options => CreateSubscriptionOptions(options, settings));

        // SDS-OPC-69 — Reset the filter before monitored items are added
        deadbandFilter.Reset();

        foreach (var tag in tags)
        {
            await AddTagAsync(_subscription, tag, cancellationToken);
        }

        logger.LogInformation("Connected to {EndpointUrl}, monitoring {Count} tags", settings.EndpointUrl, _tagsByItemName.Count);
    }

    // SDS-OPC-321, SDS-OPC-322, SDS-EMAP-135 — Custom types of each session loaded
    private async Task LoadComplexTypesAsync(ManagedSession session, CancellationToken cancellationToken)
    {
        using var typeSystem = new ComplexTypeSystemFactory(telemetry).Create(session);
        if (await typeSystem.LoadAsync(onlyEnumTypes: false, throwOnError: false, cancellationToken))
        {
            return;
        }

        // SDS-OPC-141, SDS-OPC-329 — Finding the unloaded types never fails the attempt
        try
        {
            var structureTypes = await ServerStructureTypesAsync(session, cancellationToken);
            ReportUnloadedStructureTypes(structureTypes, id => session.Factory.TryGetEncodeableType(id, out _));
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Finding the structure data types that device {DeviceName} could not load failed", DeviceName);
        }
    }

    /// <summary>
    /// Returns the concrete structure data types the server defines outside namespace 0, from the session's type tree.
    /// </summary>
    /// <param name="session">Session whose type tree the type loading filled.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Data type id and browse name of each concrete server-defined structure type.</returns>
    // SDS-OPC-329 — Server structure types to check after a partial load
    private static async Task<List<(ExpandedNodeId Id, string Name)>> ServerStructureTypesAsync(ManagedSession session, CancellationToken cancellationToken)
    {
        var found = new List<(ExpandedNodeId Id, string Name)>();
        if (session.NodeCache.TypeTree is not { } typeTree)
        {
            return found;
        }

        var visited = new HashSet<NodeId>();
        var pending = new Queue<NodeId>();
        pending.Enqueue(DataTypeIds.Structure);
        while (pending.TryDequeue(out var typeId))
        {
            var subTypes = await typeTree.FindSubTypesAsync(typeId, cancellationToken);
            for (var i = 0; i < subTypes.Count; i++)
            {
                var subType = subTypes[i];
                if (!visited.Add(subType))
                {
                    continue;
                }

                pending.Enqueue(subType);
                if (subType.NamespaceIndex != 0
                    && await session.NodeCache.FindAsync(subType, cancellationToken) is DataTypeNode { IsAbstract: false } node)
                {
                    found.Add((subType, node.BrowseName.Name ?? subType.ToString()));
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Logs one Error per structure data type that the type loading left without a decodable type.
    /// </summary>
    /// <param name="structureTypes">Concrete server-defined structure types.</param>
    /// <param name="isLoaded">Whether the session can decode a data type.</param>
    // SDS-OPC-329 — Error per unloadable structure data type
    internal void ReportUnloadedStructureTypes(IEnumerable<(ExpandedNodeId Id, string Name)> structureTypes, Func<ExpandedNodeId, bool> isLoaded)
    {
        foreach (var (id, name) in structureTypes)
        {
            if (!isLoaded(id))
            {
                OpcUaLog.StructureTypeLoadFailed(logger, DeviceName, name);
            }
        }
    }

    /// <summary>
    /// Sets the subscription options from the device settings.
    /// </summary>
    /// <param name="options">SDK default subscription options.</param>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <returns>The options for the subscription.</returns>
    // SDS-OPC-67, SDS-OPC-158, SDS-OPC-165, SDS-OPC-307 — Publishing interval, enabled, keep-alive and lifetime counts
    internal static SubscriptionOptions CreateSubscriptionOptions(SubscriptionOptions options, OpcUaSettings settings) => options with
    {
        PublishingInterval = TimeSpan.FromMilliseconds(settings.PublishingInterval),
        PublishingEnabled = true,
        KeepAliveCount = KeepAliveCount(settings.PublishingInterval),
        LifetimeCount = LifetimeCount(settings.PublishingInterval, settings.SessionTimeout)
    };

    /// <summary>
    /// Returns the lifetime count that keeps the subscription alive at least as long as the session.
    /// </summary>
    /// <param name="publishingInterval">Publishing interval in milliseconds, above 0.</param>
    /// <param name="sessionTimeout">Session timeout in milliseconds.</param>
    /// <returns>max(3 × keep-alive count, ceil(sessionTimeout / publishingInterval)).</returns>
    // SDS-OPC-307 — Lifetime count covers the session timeout
    internal static uint LifetimeCount(int publishingInterval, int sessionTimeout)
    {
        var coversSession = (sessionTimeout + (long)publishingInterval - 1) / publishingInterval;
        return (uint)Math.Max(3L * KeepAliveCount(publishingInterval), coversSession);
    }

    /// <summary>
    /// Returns the keep-alive count that requests a keep-alive interval of at most 1000 ms,
    /// or one publishing interval when the publishing interval is above 1000 ms.
    /// </summary>
    /// <param name="publishingInterval">Publishing interval in milliseconds, above 0.</param>
    /// <returns>max(1, 1000 / publishingInterval) in integer division.</returns>
    // SDS-OPC-165 — Keep-alive count max(1, 1000 / PublishingInterval)
    internal static uint KeepAliveCount(int publishingInterval) => (uint)Math.Max(1, 1000 / publishingInterval);

    /// <summary>
    /// Returns the keep-alive interval requested for a publishing interval.
    /// </summary>
    /// <param name="publishingInterval">Publishing interval in milliseconds, above 0.</param>
    /// <returns>The publishing interval times <see cref="KeepAliveCount"/>.</returns>
    // SDS-OPC-286 — Requested keep-alive interval to compare with
    internal static TimeSpan RequestedKeepAliveInterval(int publishingInterval)
        => TimeSpan.FromMilliseconds(publishingInterval) * KeepAliveCount(publishingInterval);

    /// <summary>
    /// Session builder arguments taken from the device and its settings.
    /// </summary>
    /// <param name="EndpointUrl">Endpoint URL of the server.</param>
    /// <param name="SecurityMode">Message security mode of the endpoint.</param>
    /// <param name="SessionName">Name of the session.</param>
    /// <param name="SessionTimeout">Requested session timeout.</param>
    /// <param name="CheckDomain">Whether the endpoint host name is checked against the server certificate.</param>
    /// <param name="SecurityPolicyUri">Security policy URI of the endpoint, or <c>null</c> for any policy.</param>
    internal readonly record struct SessionBuilderArguments(
        string EndpointUrl, MessageSecurityMode SecurityMode, string SessionName, TimeSpan SessionTimeout, bool CheckDomain,
        string? SecurityPolicyUri);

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
        TimeSpan.FromMilliseconds(settings.SessionTimeout),
        // SDS-OPC-306 — Host name check on, the builder default is off
        CheckDomain: true,
        // SDS-EMAP-10 — Basic256 policy when configured, else null
        SecurityPolicyUri: settings.SecurityPolicy == OpcUaSecurityPolicy.Basic256 ? SecurityPolicies.Basic256 : null);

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
            // SDS-EMAP-41 — A changed tag reads its value kind again
            _valueKinds.TryRemove(name, out _);
            // SDS-EMAP-136 — A removed or changed tag leaves the analog items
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
            // SDS-EMAP-136 — A removed or changed tag leaves the analog items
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

        // SDS-EMAP-15, SDS-EMAP-16, SDS-EMAP-17 — Missing namespace URI: log, tag-error path, return
        if (nodeId.IsNull && TagAddressResolver.IsNamespaceUriAddress(tag.Address))
        {
            OpcUaLog.NamespaceUriMissing(logger, tag.Name, tag.Id, tag.Address);
            PublishTagError(tag);
            return;
        }

        if (browsePath is { } parsed)
        {
            // SDS-EMAP-19 — Resolved on every add, kept only in a local
            nodeId = await ResolveBrowsePathAsync(ViewServices!, NamespaceUris!, parsed.ImmName, parsed.Elements, cancellationToken);
            // SDS-EMAP-20, SDS-EMAP-21, SDS-EMAP-17 — Unresolved browse path: log, tag-error path, return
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
    /// Resolves a parsed browse path to the one node it leads to, starting at the named IMM interface under the DeviceSet.
    /// </summary>
    /// <param name="views">View services of the current session.</param>
    /// <param name="namespaceUris">Namespace table of the current session.</param>
    /// <param name="immName">IMM name of the address.</param>
    /// <param name="elements">Elements of the address.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The node id, or <see cref="NodeId.Null"/> when the path does not lead to exactly one node.</returns>
    // SDS-EMAP-18 — Browse path resolved from the IMM interface
    private static async Task<NodeId> ResolveBrowsePathAsync(IViewServiceSetClientMethods views, NamespaceTable namespaceUris, string immName,
        IReadOnlyList<(string? NamespaceUri, string Name)> elements, CancellationToken cancellationToken)
    {
        var deviceSet = ExpandedNodeId.ToNodeId(EuromapIds.DeviceSet, namespaceUris);
        if (deviceSet.IsNull)
        {
            return NodeId.Null;
        }

        // SDS-EMAP-112 — The one DeviceSet child named like the IMM, namespace ignored
        var browse = new BrowseDescription
        {
            NodeId = deviceSet,
            BrowseDirection = BrowseDirection.Forward,
            ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
            IncludeSubtypes = true,
            ResultMask = (uint)BrowseResultMask.BrowseName
        };
        var browseResponse = await views.BrowseAsync(null!, null!, 0, new[] { browse }, cancellationToken);
        ReferenceDescription? imm = null;
        foreach (var reference in browseResponse.Results[0].References.Span)
        {
            if (reference.BrowseName.Name == immName)
            {
                if (imm is not null)
                {
                    return NodeId.Null;
                }

                imm = reference;
            }
        }

        if (imm is null || TagAddressResolver.BuildRelativePath(elements, namespaceUris, imm.BrowseName.NamespaceIndex) is not { } relativePath)
        {
            return NodeId.Null;
        }

        // SDS-EMAP-18 — Translate from the IMM interface
        var path = new BrowsePath { StartingNode = ExpandedNodeId.ToNodeId(imm.NodeId, namespaceUris), RelativePath = relativePath };
        var translateResponse = await views.TranslateBrowsePathsToNodeIdsAsync(null!, new[] { path }, cancellationToken);
        var result = translateResponse.Results[0];
        // SDS-EMAP-20 — Bad result or not exactly one target
        if (StatusCode.IsBad(result.StatusCode) || result.Targets.Count != 1)
        {
            return NodeId.Null;
        }

        return ExpandedNodeId.ToNodeId(result.Targets[0].TargetId, namespaceUris);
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
    /// Reads the value kind of a tag on a EUROMAP 77 device and keeps it for the tag's notifications.
    /// </summary>
    /// <param name="tag">Tag being added.</param>
    /// <param name="nodeId">Node the tag monitors.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-EMAP-41, SDS-EMAP-128, SDS-EMAP-131 — DataType and VariableType read once per add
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

        // SDS-EMAP-134 — Failed read logged at Error, data type conversion kept
        try
        {
            var (kind, analogItem) = await ReadValueKindAsync(views, attributes, typeTree, namespaceUris, tag.Id, nodeId, cancellationToken);
            if (kind is not null)
            {
                _valueKinds[name] = kind;
            }

            // SDS-EMAP-136 — Analog item kept for the discovery result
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

    /// <summary>
    /// Chooses the EUROMAP 77 converter of a variable from its VariableType and DataType, with the names it needs.
    /// </summary>
    /// <param name="views">View services of the session.</param>
    /// <param name="attributes">Attribute services of the session.</param>
    /// <param name="typeTree">Type tree of the session.</param>
    /// <param name="namespaceUris">Namespace table of the session.</param>
    /// <param name="tagId">Id of the tag that monitors the variable.</param>
    /// <param name="nodeId">The variable.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The value kind, <c>null</c> when the data type conversion applies, and the analog item, <c>null</c> unless a BaseAnalogType variable or subtype.</returns>
    // SDS-EMAP-41 — VariableType browsed once for the value kind and analog item
    internal static async Task<(ValueKind? Kind, DiscoveredAnalogItem? AnalogItem)> ReadValueKindAsync(IViewServiceSetClientMethods views,
        IAttributeServiceSetClientMethods attributes, IAsyncTypeTable typeTree, NamespaceTable namespaceUris, Guid tagId, NodeId nodeId,
        CancellationToken cancellationToken)
    {
        var browse = new BrowseDescription
        {
            NodeId = nodeId,
            BrowseDirection = BrowseDirection.Forward,
            ReferenceTypeId = ReferenceTypeIds.HasTypeDefinition,
            IncludeSubtypes = false,
            ResultMask = (uint)BrowseResultMask.None
        };
        var browseResponse = await views.BrowseAsync(null!, null!, 0, new[] { browse }, cancellationToken);
        var references = browseResponse.Results[0].References.Span;
        var variableType = references.Length > 0 ? ExpandedNodeId.ToNodeId(references[0].NodeId, namespaceUris) : NodeId.Null;

        var kind = await ChooseValueKindAsync(views, attributes, namespaceUris, nodeId, variableType, cancellationToken);
        // SDS-EMAP-136 — EngineeringUnits and EURange of a BaseAnalogType variable or subtype
        var analogItem = !variableType.IsNull && await typeTree.IsTypeOfAsync(variableType, VariableTypeIds.BaseAnalogType, cancellationToken)
            ? await ReadAnalogItemAsync(views, attributes, namespaceUris, tagId, nodeId, cancellationToken)
            : null;
        return (kind, analogItem);
    }

    // SDS-EMAP-41 — Converter chosen from VariableType, then DataType
    private static async Task<ValueKind?> ChooseValueKindAsync(IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes,
        NamespaceTable namespaceUris, NodeId nodeId, NodeId variableType, CancellationToken cancellationToken)
    {
        // SDS-EMAP-128 — OptionSetValues property of an OptionSetType variable
        if (variableType == VariableTypeIds.OptionSetType)
        {
            var optionSetValues = await ReadPropertyAsync(views, attributes, namespaceUris, nodeId, BrowseNames.OptionSetValues, cancellationToken);
            // SDS-EMAP-129 — Missing or Bad property keeps the kind without names
            return new ValueKind(ValueKindType.OptionSet, optionSetValues.TryGetValue(out ArrayOf<LocalizedText> texts) ? OptionSetConverter.Names(texts) : NoNames);
        }

        // SDS-EMAP-131 — EnumValues property of a MultiStateValueDiscreteType variable
        if (variableType == VariableTypeIds.MultiStateValueDiscreteType)
        {
            var enumValues = await ReadPropertyAsync(views, attributes, namespaceUris, nodeId, BrowseNames.EnumValues, cancellationToken);
            // SDS-EMAP-132 — Missing or Bad property keeps the kind without names
            return new ValueKind(ValueKindType.MultiState, enumValues.TryGetStructure(out ArrayOf<EnumValueType> entries) ? MultiStateConverter.Names(entries) : NoNames);
        }

        var dataType = await ReadAttributeAsync(attributes, nodeId, Attributes.DataType, cancellationToken);
        if (!dataType.TryGetValue(out NodeId dataTypeId))
        {
            return null;
        }

        // SDS-EMAP-38 — Duration data type
        if (dataTypeId == DataTypeIds.Duration)
        {
            return new ValueKind(ValueKindType.Duration, NoNames);
        }

        // SDS-EMAP-39 — Image data type or one of its standard subtypes
        if (dataTypeId == DataTypeIds.Image || dataTypeId == DataTypeIds.ImageBMP || dataTypeId == DataTypeIds.ImageGIF
            || dataTypeId == DataTypeIds.ImageJPG || dataTypeId == DataTypeIds.ImagePNG)
        {
            return new ValueKind(ValueKindType.Image, NoNames);
        }

        var definition = await ReadAttributeAsync(attributes, dataTypeId, Attributes.DataTypeDefinition, cancellationToken);
        if (definition.AsBoxedObject() is not ExtensionObject extension || !extension.TryGetValue(out EnumDefinition? enumDefinition) || enumDefinition is null)
        {
            return null;
        }

        // SDS-EMAP-133 — OptionSet data type with the names of its definition
        if (enumDefinition.IsOptionSet)
        {
            return new ValueKind(ValueKindType.OptionSet, OptionSetConverter.Names(enumDefinition));
        }

        // SDS-EMAP-34 — EnumDefinition of an Enumeration data type
        return new ValueKind(ValueKindType.Enumeration, EnumerationConverter.Names(enumDefinition));
    }

    // SDS-EMAP-136 — Both properties in one translate and one read
    private static async Task<DiscoveredAnalogItem> ReadAnalogItemAsync(IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes,
        NamespaceTable namespaceUris, Guid tagId, NodeId nodeId, CancellationToken cancellationToken)
    {
        var paths = new[] { PropertyPath(nodeId, BrowseNames.EngineeringUnits), PropertyPath(nodeId, BrowseNames.EURange) };
        var translated = await views.TranslateBrowsePathsToNodeIdsAsync(null!, paths, cancellationToken);
        var reads = new ReadValueId[paths.Length];
        for (var i = 0; i < paths.Length; i++)
        {
            var result = translated.Results[i];
            var target = StatusCode.IsBad(result.StatusCode) || result.Targets.Count != 1 ? NodeId.Null : ExpandedNodeId.ToNodeId(result.Targets[0].TargetId, namespaceUris);
            reads[i] = new ReadValueId { NodeId = target, AttributeId = Attributes.Value };
        }

        var response = await attributes.ReadAsync(null!, 0, TimestampsToReturn.Neither, reads, cancellationToken);
        var values = new Variant[paths.Length];
        for (var i = 0; i < paths.Length; i++)
        {
            values[i] = StatusCode.IsGood(response.Results[i].StatusCode) ? response.Results[i].WrappedValue : Variant.Null;
        }

        // SDS-EMAP-136 — null where the server does not provide a property
        var engineeringUnits = values[0].AsBoxedObject() is ExtensionObject euExtension && euExtension.TryGetValue(out EUInformation? eu) && eu is not null
            ? new DiscoveredEngineeringUnits(eu.DisplayName.Text ?? string.Empty, eu.UnitId)
            : null;
        var euRange = values[1].AsBoxedObject() is ExtensionObject rangeExtension && rangeExtension.TryGetValue(out Opc.Ua.Range? range) && range is not null
            ? new DiscoveredRange(range.Low, range.High)
            : null;
        return new DiscoveredAnalogItem(tagId, engineeringUnits, euRange);
    }

    // SDS-EMAP-136, SDS-EMAP-128, SDS-EMAP-131 — Relative path to a property by its standard BrowseName
    private static BrowsePath PropertyPath(NodeId nodeId, string browseName)
    {
        var element = new RelativePathElement
        {
            ReferenceTypeId = ReferenceTypeIds.HasProperty,
            IsInverse = false,
            IncludeSubtypes = false,
            TargetName = new QualifiedName(browseName)
        };
        return new BrowsePath { StartingNode = nodeId, RelativePath = new RelativePath { Elements = new[] { element } } };
    }

    private static readonly IReadOnlyDictionary<long, string> NoNames = new Dictionary<long, string>();

    // SDS-EMAP-128, SDS-EMAP-131 — Property of a variable by its standard BrowseName
    private static async Task<Variant> ReadPropertyAsync(IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes,
        NamespaceTable namespaceUris, NodeId nodeId, string browseName, CancellationToken cancellationToken)
    {
        var path = PropertyPath(nodeId, browseName);
        var response = await views.TranslateBrowsePathsToNodeIdsAsync(null!, new[] { path }, cancellationToken);
        var result = response.Results[0];
        if (StatusCode.IsBad(result.StatusCode) || result.Targets.Count != 1)
        {
            return Variant.Null;
        }

        return await ReadAttributeAsync(attributes, ExpandedNodeId.ToNodeId(result.Targets[0].TargetId, namespaceUris), Attributes.Value, cancellationToken);
    }

    // SDS-EMAP-41 — One attribute, null unless Good
    private static async Task<Variant> ReadAttributeAsync(IAttributeServiceSetClientMethods attributes, NodeId nodeId, uint attributeId,
        CancellationToken cancellationToken)
    {
        var read = new ReadValueId { NodeId = nodeId, AttributeId = attributeId };
        var response = await attributes.ReadAsync(null!, 0, TimestampsToReturn.Neither, new[] { read }, cancellationToken);
        var result = response.Results[0];
        return StatusCode.IsGood(result.StatusCode) ? result.WrappedValue : Variant.Null;
    }

    /// <inheritdoc />
    // SDS-OPC-107, SDS-OPC-122 — Exactly one Write service call, no retry
    public async Task<StatusCode> WriteAsync(Tag tag, Variant value, CancellationToken cancellationToken)
    {
        var session = Volatile.Read(ref _session) ?? throw new InvalidOperationException($"Device {DeviceName} has no open session.");
        NodeId nodeId;
        if (TagAddressResolver.IsBrowsePathAddress(tag.Address))
        {
            // SDS-EMAP-137 — Browse path resolved from the IMM interface
            var (immName, elements) = TagAddressResolver.ParseBrowsePathAddress(tag.Address);
            nodeId = await ResolveBrowsePathAsync(ViewServices!, NamespaceUris!, immName, elements, cancellationToken);
        }
        else
        {
            // SDS-OPC-352, SDS-EMAP-105 — Address resolved over the session namespace table
            nodeId = TagAddressResolver.Resolve(tag.Address, NamespaceUris!);
        }

        // SDS-OPC-353, SDS-EMAP-137 — Unresolved address throws as with no session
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
            // SDS-EMAP-29 — NodeVersion values go to the EUROMAP 77 part
            _ = _euromapSession?.OnDataChange(itemName);
            return;
        }

        // SDS-EMAP-41 — Value kind read at add time chooses the converter
        _valueKinds.TryGetValue(itemName!, out var kind);
        var queued = pipeline.Process(tag, value, publishTime, receivedAt, kind);
        if (queued is not null)
        {
            pipeline.TryWrite(queued);
        }
    }

    /// <inheritdoc />
    // SDS-EMAP-28 — Events go to the EUROMAP 77 part without blocking
    public ValueTask OnEventDataNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<EventNotification> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
    {
        var events = notification.Span;
        for (var i = 0; i < events.Length; i++)
        {
            // SDS-OPC-141 — SDK callback never throws, failures are logged
            try
            {
                _ = _euromapSession?.OnEvent(events[i].MonitoredItem?.Name, events[i].Fields);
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
                    RequestedKeepAliveInterval(settings.PublishingInterval));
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
            // SDS-EMAP-127 — Server-rejected watch item logged at Error
            else if (_euromapSession?.TryForgetRejectedWatch(item.Name) == true)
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
        // SDS-EMAP-02 — The EUROMAP 77 part ends with the session
        Interlocked.Exchange(ref _euromapSession, null)?.End();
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
