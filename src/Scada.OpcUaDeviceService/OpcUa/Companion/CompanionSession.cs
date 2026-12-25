using System.Collections.Concurrent;
using System.Threading.Channels;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;
using Scada.EventStore;
using EventRecord = Scada.EventStore.EventRecord;
using Scada.OpcUaDeviceService.Diagnostics;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// Companion part of one OPC UA session. <see cref="OpcUaConnection"/> creates it only for a device
/// whose interface profile is not <see cref="InterfaceProfile.None"/>, and it ends with the session.
/// </summary>
// SDS-CMP-06 — Only starter of discovery and event items
internal sealed class CompanionSession
{
    // Cancelled when the session ends, so no discovery outlives its session.
    private readonly CancellationTokenSource _sessionEnd = new();
    // Token of _sessionEnd, read without touching the source after End disposed it.
    private readonly CancellationToken _sessionEndToken;
    // SDS-CMP-114 — One gate for every discovery of the session
    private readonly SemaphoreSlim _gate = new(1, 1);
    // SDS-CMP-36, SDS-CMP-37 — Interface of each event and NodeVersion item
    private readonly ConcurrentDictionary<string, InterfaceWatch> _watchesByItemName = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<NodeId, InterfaceWatch> _watchesByInterface = new();
    // SDS-CMP-37 — NodeVersion items that delivered their first notification
    private readonly ConcurrentDictionary<string, byte> _notifiedItems = new(StringComparer.Ordinal);
    // SDS-CMP-58, SDS-CMP-127 — Interface name of each event item
    private readonly ConcurrentDictionary<string, string> _eventItems = new(StringComparer.Ordinal);
    // SDS-CMP-180 — Received events in arrival order, one mapping task
    private readonly Channel<QueuedEvent> _events = Channel.CreateUnbounded<QueuedEvent>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task _eventReader;
    private readonly InterfaceDiscovery _discovery;
    // SDS-CMP-254 — Empty facet set before the first discovery completes
    private static readonly IReadOnlySet<string> NoFacets = new HashSet<string>();
    // SDS-CMP-225 — Facet set of the first discovery, null until it completes
    private IReadOnlySet<string>? _facets;
    private readonly Func<DiscoveryResult, CancellationToken, ValueTask> _publish;
    private readonly Func<EventRecord, CancellationToken, ValueTask> _publishEvent;
    // SDS-CMP-201 — Alarm change records go to a delegate
    private readonly Func<AlarmRecord, CancellationToken, ValueTask> _publishAlarm;
    private readonly INodeCache _nodeCache;
    private readonly NamespaceTable _namespaceUris;
    private readonly ILogger _logger;
    private readonly Guid _deviceId;
    private readonly string _deviceName;
    private readonly Action _onFailed;
    // SDS-CMP-176 — Whether a failed first discovery calls onFailed
    private readonly bool _reconnectOnFailedDiscovery;
    // SDS-CMP-69 — Subscription of the event items, set once all are added
    private ISubscription? _eventSubscription;
    // SDS-CMP-69 — 1 once ConditionRefresh has started
    private int _refreshStarted;
    // SDS-CMP-131 — 1 once a failure ended the connection
    private int _failed;
    // SDS-CMP-115 — 1 while a model change waits for one more discovery
    private int _pending;
    // SDS-CMP-119 — 1 once End has run
    private int _ended;
    // SDS-CMP-172 — 1 once the first discovery of the session has started
    private int _firstStarted;

    /// <summary>
    /// Creates the companion part of a new session.
    /// </summary>
    /// <param name="profile">Companion profile of the device.</param>
    /// <param name="discovery">Discovery over the established session.</param>
    /// <param name="publish">Publishes a completed discovery result.</param>
    /// <param name="publishEvent">Hands one event record to the event queue of the device.</param>
    /// <param name="publishAlarm">Hands one alarm change record to the alarm queue of the device.</param>
    /// <param name="nodeCache">Node cache of the session, for the event type tests and names.</param>
    /// <param name="namespaceUris">Namespace table of the session.</param>
    /// <param name="logger">Logger for failed and ended discoveries, refused watch items, and event failures.</param>
    /// <param name="deviceId">Id of the served device.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="onFailed">Ends the connection after a failed condition refresh or a failed first discovery.</param>
    /// <param name="reconnectOnFailedDiscovery">Whether a failed first discovery calls <paramref name="onFailed"/>.</param>
    // SDS-CMP-04, SDS-CMP-118, SDS-CMP-130, SDS-CMP-137, SDS-CMP-176, SDS-CMP-201 — Callbacks and settings fixed at construction
    internal CompanionSession(CompanionProfile profile, InterfaceDiscovery discovery, Func<DiscoveryResult, CancellationToken, ValueTask> publish,
        Func<EventRecord, CancellationToken, ValueTask> publishEvent, Func<AlarmRecord, CancellationToken, ValueTask> publishAlarm, INodeCache nodeCache, NamespaceTable namespaceUris, ILogger logger,
        Guid deviceId, string deviceName, Action onFailed, bool reconnectOnFailedDiscovery)
    {
        Profile = profile;
        _discovery = discovery;
        _publish = publish;
        _publishEvent = publishEvent;
        _publishAlarm = publishAlarm;
        _nodeCache = nodeCache;
        _namespaceUris = namespaceUris;
        _logger = logger;
        _deviceId = deviceId;
        _deviceName = deviceName;
        _onFailed = onFailed;
        _reconnectOnFailedDiscovery = reconnectOnFailedDiscovery;
        _sessionEndToken = _sessionEnd.Token;
        // SDS-CMP-180 — The one task that maps the received events
        _eventReader = Task.Run(ReadEventsAsync, CancellationToken.None);
    }

    /// <summary>The companion profile of the device.</summary>
    // SDS-CMP-04 — Profile the session's discovery uses
    internal CompanionProfile Profile { get; }

    /// <summary>The facet set of the first discovery of the session, or <c>null</c> before it has completed.</summary>
    // SDS-CMP-225 — Facet set of the first discovery
    internal IReadOnlySet<string>? Facets => Volatile.Read(ref _facets);

    /// <summary>
    /// Finds the facet that owns the first object of an object path and that the server does not list.
    /// </summary>
    /// <param name="objectPath">Parsed object path below an Interface.</param>
    /// <returns>The missing facet, or <c>null</c> when the object needs no facet or the server lists it.</returns>
    // SDS-CMP-226 — Missing facet of the first object path element
    internal ProfileFacet? MissingFacet(IReadOnlyList<(string? NamespaceUri, string Name)> objectPath)
    {
        if (objectPath.Count == 0)
        {
            return null;
        }

        // SDS-CMP-254 — No discovery completed: facet set treated as empty
        var facets = Facets ?? NoFacets;
        foreach (var facet in Profile.Facets)
        {
            var first = objectPath[0];
            var named = first.NamespaceUri is null ? facet.ObjectName?.Name == first.Name : facet.ObjectName == first;
            if (named && !facets.Contains(facet.Uri))
            {
                return facet;
            }
        }

        return null;
    }

    /// <summary>The event reader, which completes once <see cref="End"/> has run and the queued events are drained.</summary>
    internal Task EventReader => _eventReader;

    /// <summary>
    /// Runs the first discovery in the background, adds the items that repeat it, and hands its result to the publish callback.
    /// </summary>
    /// <param name="subscription">Subscription of the session, for the event and NodeVersion items.</param>
    /// <returns>A task that completes when the discovery, its publish, and any pending repeat have ended. It never faults.</returns>
    // SDS-CMP-06, SDS-CMP-28, SDS-CMP-41, SDS-CMP-172 — Discover once per session, then publish
    internal Task StartDiscovery(ISubscription subscription)
        => Interlocked.Exchange(ref _firstStarted, 1) == 0
            ? Task.Run(() => RunUnderGateAsync(subscription), CancellationToken.None)
            : Task.CompletedTask;

    /// <summary>
    /// Repeats the discovery of the Interface of an event item when a model change names a node of one of its containers.
    /// </summary>
    /// <param name="itemName">Name of the monitored item that delivered the event.</param>
    /// <param name="fields">Event fields, the Changes field of GeneralModelChangeEventType first.</param>
    /// <returns>A task that completes when the event of an event item is handled, or when the discoveries it ran have ended,
    /// at once when another discovery takes the rerun. It never faults.</returns>
    // SDS-CMP-36 — Repeat when a model change names a container node
    internal Task OnEvent(string? itemName, ArrayOf<Variant> fields)
    {
        // SDS-CMP-177, SDS-CMP-180 — Event item events queued, mapped off the SDK thread
        if (itemName is not null && _eventItems.TryGetValue(itemName, out var interfaceName))
        {
            return QueueEvent(interfaceName, fields);
        }

        if (itemName is null || !_watchesByItemName.TryGetValue(itemName, out var watch) || fields.Count == 0
            || !fields.Span[0].TryGetStructure(out ArrayOf<ModelChangeStructureDataType> changes))
        {
            return Task.CompletedTask;
        }

        foreach (var change in changes.Span)
        {
            if (change is not null && watch.ContainerNodes.Contains(change.Affected))
            {
                return RepeatAsync();
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Repeats the discovery of the Interface of a NodeVersion item on each change after its first notification.
    /// </summary>
    /// <param name="itemName">Name of the monitored item that delivered the value.</param>
    /// <returns>A task that completes when the discoveries it ran have ended, at once when another discovery takes the rerun. It never faults.</returns>
    // SDS-CMP-37 — Repeat on each NodeVersion change after the first notification
    internal Task OnDataChange(string? itemName)
    {
        if (itemName is null || !_watchesByItemName.ContainsKey(itemName) || _notifiedItems.TryAdd(itemName, 0))
        {
            return Task.CompletedTask;
        }

        return RepeatAsync();
    }

    /// <summary>
    /// Ends the companion part with its session, cancels a running discovery, and releases its resources.
    /// A second call does nothing.
    /// </summary>
    // SDS-CMP-06, SDS-CMP-119 — Cancel, then dispose once no discovery holds the gate
    internal void End()
    {
        if (Interlocked.Exchange(ref _ended, 1) == 1)
        {
            return;
        }

        _sessionEnd.Cancel();
        // SDS-CMP-180 — Channel completed at session end
        _events.Writer.TryComplete();
        if (TryEnterGate())
        {
            DisposeResources();
        }
    }

    /// <summary>
    /// Forgets a model change or NodeVersion item that the server rejected.
    /// </summary>
    /// <param name="itemName">Name of the rejected monitored item.</param>
    /// <returns><c>true</c> the first time for a model change or NodeVersion item of this session, otherwise <c>false</c>.</returns>
    // SDS-CMP-40 — Server-rejected watch item reported once
    internal bool TryForgetRejectedWatch(string itemName) => _watchesByItemName.TryRemove(itemName, out _);

    /// <summary>
    /// Checks the event items after the subscription applied its items: logs and drops each rejected one,
    /// and starts the condition refresh once all others are created, if any.
    /// </summary>
    // SDS-CMP-69, SDS-CMP-127, SDS-CMP-259 — Refresh once all accepted event items are Created
    internal void CheckEventItems()
    {
        if (Volatile.Read(ref _eventSubscription) is not { } subscription || _eventItems.IsEmpty || Volatile.Read(ref _failed) == 1)
        {
            return;
        }

        var pending = false;
        foreach (var (itemName, interfaceName) in _eventItems)
        {
            if (!subscription.MonitoredItems.TryGetMonitoredItemByName(itemName, out var item) || item is null)
            {
                pending = true;
                continue;
            }

            if (item.Created)
            {
                continue;
            }

            // SDS-CMP-127, SDS-CMP-259 — Item the server did not create, dropped once
            if (item.Error is { } error && StatusCode.IsBad(error.StatusCode))
            {
                if (_eventItems.TryRemove(itemName, out _))
                {
                    OpcUaLog.EventItemRejected(_logger, _deviceName, interfaceName, error.StatusCode);
                }

                continue;
            }

            pending = true;
        }

        // SDS-CMP-259 — No refresh while waiting or without accepted items
        if (pending || _eventItems.IsEmpty)
        {
            return;
        }

        if (Interlocked.Exchange(ref _refreshStarted, 1) == 0)
        {
            _ = Task.Run(() => RefreshConditionsAsync(subscription), CancellationToken.None);
        }
    }

    // SDS-CMP-114, SDS-CMP-115 — First discovery, then one rerun per pending flag
    private async Task RunUnderGateAsync(ISubscription? subscription)
    {
        while (TryEnterGate())
        {
            try
            {
                if (subscription is not null)
                {
                    await RunDiscoveryAsync(subscription);
                    subscription = null;
                }

                while (!_sessionEndToken.IsCancellationRequested && Interlocked.Exchange(ref _pending, 0) == 1)
                {
                    await RunDiscoveryAsync(null);
                }
            }
            finally
            {
                ExitGate();
            }

            // A change that set the flag after the last check and found the gate taken runs here.
            if (Volatile.Read(ref _pending) == 0 || _sessionEndToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    // SDS-CMP-42, SDS-CMP-116 — Failed discovery logged at Error, ended one at Information
    private async Task RunDiscoveryAsync(ISubscription? subscription)
    {
        var sessionEnd = _sessionEndToken;
        if (sessionEnd.IsCancellationRequested)
        {
            return;
        }

        DiscoveryResult result;
        try
        {
            result = await _discovery.DiscoverAsync(sessionEnd);
        }
        // SDS-CMP-116 — Session ended while DiscoverAsync ran
        catch (Exception) when (sessionEnd.IsCancellationRequested)
        {
            OpcUaLog.DiscoveryEnded(_logger, _deviceName);
            return;
        }
        // SDS-OPC-141, SDS-CMP-42 — A failed discovery is logged, never rethrown
        catch (Exception ex)
        {
            LogFailure(ex);
            // SDS-CMP-174, SDS-CMP-175 — Failed first discovery fails the connection only when configured
            if (subscription is not null && _reconnectOnFailedDiscovery)
            {
                FailFirstDiscovery();
            }

            return;
        }

        try
        {
            if (subscription is not null)
            {
                // SDS-CMP-225 — Facet set written before the event items are added
                Volatile.Write(ref _facets, result.Facets);
                AddItems(subscription, result);
            }
            else
            {
                UpdateWatches(result);
            }

            await _publish(result, sessionEnd);
        }
        catch (OperationCanceledException) when (sessionEnd.IsCancellationRequested)
        {
            // The session ended.
        }
        // SDS-OPC-141 — A failed publish is logged, never rethrown
        catch (Exception ex)
        {
            LogFailure(ex);
        }
    }

    // SDS-CMP-174, SDS-CMP-131 — onFailed called once per session
    private void FailFirstDiscovery()
    {
        if (Interlocked.Exchange(ref _failed, 1) == 0)
        {
            _onFailed();
        }
    }

    // SDS-CMP-42 — Failed discovery or publish at Error
    private void LogFailure(Exception exception) => OpcUaLog.DiscoveryFailed(_logger, exception, _deviceName);

    // SDS-CMP-36, SDS-CMP-37, SDS-CMP-130 — Model change, NodeVersion, and event items per Interface
    private void AddItems(ISubscription subscription, DiscoveryResult result)
    {
        LogMissingFacetEventTypes(result);
        foreach (var info in result.Interfaces)
        {
            var watch = new InterfaceWatch { ContainerNodes = info.ContainerNodes };
            _watchesByInterface[info.NodeId] = watch;
            // SDS-CMP-36, SDS-CMP-113 — One companion/ model change item per Interface
            var eventItemName = "companion/ModelChange/" + info.NodeId;
            if (subscription.TryAddMonitoredItem(eventItemName, info.NodeId,
                options => options with { AttributeId = Attributes.EventNotifier, Filter = ModelChangeFilter() }, out _))
            {
                _watchesByItemName[eventItemName] = watch;
            }
            else
            {
                // SDS-CMP-40 — Refused model change item logged
                OpcUaLog.ModelWatchRejected(_logger, _deviceName);
            }

            foreach (var nodeVersion in info.NodeVersions)
            {
                // SDS-CMP-37, SDS-CMP-113 — One companion/ item per container NodeVersion
                var itemName = "companion/NodeVersion/" + nodeVersion;
                if (subscription.TryAddMonitoredItem(itemName, nodeVersion, options => options with { AttributeId = Attributes.Value }, out _))
                {
                    _watchesByItemName[itemName] = watch;
                }
                else
                {
                    // SDS-CMP-40 — Refused NodeVersion item logged
                    OpcUaLog.ModelWatchRejected(_logger, _deviceName);
                }
            }

            AddEventItem(subscription, info, result.Facets);
        }

        // SDS-CMP-69, SDS-CMP-136 — Items may be applied before the last add
        Volatile.Write(ref _eventSubscription, subscription);
        CheckEventItems();
    }

    // SDS-CMP-102 — Each facet whose event types are left out
    private void LogMissingFacetEventTypes(DiscoveryResult result)
    {
        if (result.Interfaces.Count == 0)
        {
            return;
        }

        foreach (var facet in Profile.Facets)
        {
            if (facet.EventTypes.Count > 0 && !result.Facets.Contains(facet.Uri))
            {
                OpcUaLog.FacetMissing(_logger, _deviceName, facet.Uri);
            }
        }
    }

    // SDS-CMP-58, SDS-CMP-67 — One event item per Interface on this session's subscription
    private void AddEventItem(ISubscription subscription, InterfaceInfo info, IReadOnlySet<string> facets)
    {
        var itemName = "companion/Events/" + info.NodeId;
        // SDS-CMP-101 — Facet set of the first discovery
        var filter = EventFilterFactory.Create(Profile, facets, _namespaceUris);
        if (subscription.TryAddMonitoredItem(itemName, info.NodeId,
            options => options with { AttributeId = Attributes.EventNotifier, Filter = filter }, out _))
        {
            _eventItems[itemName] = info.Name;
        }
        else
        {
            // SDS-CMP-127, SDS-CMP-138, SDS-CMP-259 — Item the client refused, session continues
            OpcUaLog.EventItemRejected(_logger, _deviceName, info.Name, StatusCodes.Bad);
        }
    }

    // SDS-CMP-69, SDS-CMP-132, SDS-CMP-133, SDS-CMP-131 — ConditionRefresh, unsupported continues, other failures end
    private async Task RefreshConditionsAsync(ISubscription subscription)
    {
        var sessionEnd = _sessionEndToken;
        try
        {
            await subscription.ConditionRefreshAsync(sessionEnd);
        }
        catch (Exception) when (sessionEnd.IsCancellationRequested)
        {
            // The session ended.
        }
        // SDS-CMP-132 — Server without condition refresh, the session continues
        catch (ServiceResultException ex) when (OpcUaMapper.IsConditionRefreshNotSupported(ex.StatusCode))
        {
            OpcUaLog.ConditionRefreshNotSupported(_logger, _deviceName, ex.StatusCode);
        }
        // SDS-CMP-133 — A throw or a Bad result arrives as an exception
        catch (Exception ex)
        {
            if (Interlocked.Exchange(ref _failed, 1) == 0)
            {
                _logger.LogError(ex, "Condition refresh of device {DeviceName} failed with status {StatusCode}", _deviceName,
                    (ex as ServiceResultException)?.StatusCode);
                _onFailed();
            }
        }
    }

    // SDS-CMP-180 — Queue in arrival order without blocking the SDK thread
    private Task QueueEvent(string interfaceName, ArrayOf<Variant> fields)
    {
        var handled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _events.Writer.TryWrite(new QueuedEvent(interfaceName, fields, handled)) ? handled.Task : Task.CompletedTask;
    }

    // SDS-CMP-180 — One task maps the events in arrival order
    private async Task ReadEventsAsync()
    {
        await foreach (var queued in _events.Reader.ReadAllAsync(CancellationToken.None))
        {
            if (!_sessionEndToken.IsCancellationRequested)
            {
                await HandleEventAsync(queued.InterfaceName, queued.Fields);
            }

            queued.Handled.TrySetResult();
        }
    }

    // SDS-CMP-177, SDS-CMP-129 — Map and queue one event, drop it on failure
    private async Task HandleEventAsync(string interfaceName, ArrayOf<Variant> fields)
    {
        var sessionEnd = _sessionEndToken;
        try
        {
            if (!fields.Span[EventFilterFactory.EventTypeField].TryGetValue(out NodeId eventType))
            {
                throw new InvalidOperationException("The event has no EventType.");
            }

            // SDS-CMP-177 — Other event types, such as RefreshStartEventType, are ignored
            if (!await IsRequestedAsync(eventType, sessionEnd))
            {
                return;
            }

            // SDS-CMP-135 — EventTypeName is the BrowseName from the node cache
            var typeNode = await _nodeCache.GetNodeAsync(eventType, sessionEnd);
            var typeName = typeNode.BrowseName.Name ?? throw new InvalidOperationException("The event type has no BrowseName.");
            var record = CreateEventRecord(_deviceId, fields, typeName, _namespaceUris);
            // SDS-CMP-200 — Event record queued before the alarm mapping
            await _publishEvent(record, sessionEnd);
            // SDS-CMP-195 — A Condition also becomes one alarm change record
            if (record.ConditionId is not null)
            {
                await _publishAlarm(CreateAlarmRecord(record, fields), sessionEnd);
            }
        }
        catch (Exception) when (sessionEnd.IsCancellationRequested)
        {
            // The session ended.
        }
        // SDS-CMP-129 — Logged and dropped, never rethrown
        catch (Exception ex)
        {
            OpcUaLog.EventDropped(_logger, ex, _deviceName, interfaceName);
        }
    }

    // SDS-CMP-177, SDS-CMP-135 — A profile event type or one of its subtypes
    private async ValueTask<bool> IsRequestedAsync(NodeId eventType, CancellationToken cancellationToken)
    {
        // SDS-CMP-177, SDS-CMP-101 — Event types of the listed facets are requested too
        foreach (var requested in EventFilterFactory.RequestedEventTypes(Profile, Facets ?? NoFacets))
        {
            var requestedId = ExpandedNodeId.ToNodeId(requested, _namespaceUris);
            if (!requestedId.IsNull && await _nodeCache.IsTypeOfAsync(eventType, requestedId, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Builds the event record of one received event.
    /// </summary>
    /// <param name="deviceId">Id of the served device.</param>
    /// <param name="fields">Event fields in the order of the <see cref="EventFilterFactory"/> field indexes.</param>
    /// <param name="eventTypeName">BrowseName of the event type.</param>
    /// <param name="namespaceUris">Namespace table of the session.</param>
    /// <returns>The event record of kind <see cref="EventKind.Device"/>.</returns>
    /// <exception cref="InvalidOperationException">The event lacks EventId, EventType, Time, or Severity.</exception>
    /// <exception cref="OverflowException">The severity does not fit the record.</exception>
    // SDS-CMP-178, SDS-CMP-179 — One event record from the selected fields
    internal static EventRecord CreateEventRecord(Guid deviceId, ArrayOf<Variant> fields, string eventTypeName, NamespaceTable namespaceUris)
    {
        var span = fields.Span;
        if (!span[EventFilterFactory.EventIdField].TryGetValue(out ByteString eventId)
            || !span[EventFilterFactory.EventTypeField].TryGetValue(out NodeId eventType)
            || !span[EventFilterFactory.TimeField].TryGetValue(out DateTimeUtc time)
            || !span[EventFilterFactory.SeverityField].TryGetValue(out ushort severity))
        {
            throw new InvalidOperationException("The event lacks one of EventId, EventType, Time, or Severity.");
        }

        string? message = span[EventFilterFactory.MessageField].TryGetValue(out LocalizedText text) && !text.IsNull ? text.Text : null;
        string? sourceName = span[EventFilterFactory.SourceNameField].TryGetValue(out string? source) ? source : null;
        string? conditionId = span[EventFilterFactory.ConditionIdField].TryGetValue(out NodeId condition) && !condition.IsNull
            ? ToNsuString(condition, namespaceUris)
            : null;
        // SDS-CMP-178 — Device time in UTC, offset zero
        var deviceTime = new DateTimeOffset(DateTime.SpecifyKind(time.ToDateTime(), DateTimeKind.Utc));
        // SDS-CMP-215, SDS-CMP-216 — Alarm flag set exactly when a condition id is set
        var isAlarm = conditionId is not null;
        return new EventRecord(deviceId, EventKind.Device, Convert.ToBase64String(eventId.Span), ToNsuString(eventType, namespaceUris),
            eventTypeName, deviceTime, checked((short)severity), message, sourceName, conditionId, isAlarm);
    }

    /// <summary>
    /// Builds the alarm change record of one received Condition from its event record.
    /// </summary>
    /// <param name="record">Event record of the Condition, with its <see cref="EventRecord.ConditionId"/> set.</param>
    /// <param name="fields">Event fields in the order of the <see cref="EventFilterFactory"/> field indexes.</param>
    /// <returns>The alarm change record with the active state after the change.</returns>
    /// <exception cref="InvalidOperationException">Neither ActiveState/Id nor Retain is a Boolean.</exception>
    // SDS-CMP-196 — Event record properties plus Active
    internal static AlarmRecord CreateAlarmRecord(EventRecord record, ArrayOf<Variant> fields)
    {
        var span = fields.Span;
        bool active;
        // SDS-CMP-197 — ActiveState/Id when Boolean, otherwise Retain
        if (span[EventFilterFactory.ActiveStateIdField].TryGetValue(out bool activeState))
        {
            active = activeState;
        }
        else if (span[EventFilterFactory.RetainField].TryGetValue(out bool retain))
        {
            active = retain;
        }
        else
        {
            // SDS-CMP-198 — No Boolean active state, logged and dropped by the caller
            throw new InvalidOperationException("The Condition has neither a Boolean ActiveState/Id nor a Boolean Retain.");
        }

        return new AlarmRecord(record.DeviceId, record.Kind, record.EventId, record.EventType, record.EventTypeName, record.DeviceTime,
            record.Severity, record.Message, record.SourceName,
            record.ConditionId ?? throw new InvalidOperationException("The event record has no ConditionId."), active);
    }

    // SDS-CMP-179 — NodeId with its namespace URI instead of its index
    private static string ToNsuString(NodeId nodeId, NamespaceTable namespaceUris)
        => new ExpandedNodeId(nodeId, namespaceUris.GetString(nodeId.NamespaceIndex)).ToString();

    // SDS-CMP-36 — Container nodes of the latest discovery
    private void UpdateWatches(DiscoveryResult result)
    {
        foreach (var info in result.Interfaces)
        {
            if (_watchesByInterface.TryGetValue(info.NodeId, out var watch))
            {
                watch.ContainerNodes = info.ContainerNodes;
            }
        }
    }

    // SDS-CMP-36 — Changes field of GeneralModelChangeEventType events only
    private static EventFilter ModelChangeFilter()
    {
        var filter = new EventFilter();
        filter.AddSelectClause(ObjectTypeIds.GeneralModelChangeEventType, new QualifiedName(BrowseNames.Changes));
        var where = new ContentFilter();
        where.Push(FilterOperator.OfType, Variant.From(ObjectTypeIds.GeneralModelChangeEventType));
        filter.WhereClause = where;
        return filter;
    }

    // SDS-CMP-36, SDS-CMP-37, SDS-CMP-115 — Pending flag, then a discovery when the gate is free
    private Task RepeatAsync()
    {
        if (_sessionEndToken.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        Volatile.Write(ref _pending, 1);
        return Task.Run(() => RunUnderGateAsync(null), CancellationToken.None);
    }

    // SDS-CMP-114, SDS-CMP-119 — Takes the free gate, false once it is disposed
    private bool TryEnterGate()
    {
        try
        {
            return _gate.Wait(0, CancellationToken.None);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    // SDS-CMP-114, SDS-CMP-119 — Releases the gate, or disposes when the session ended
    private void ExitGate()
    {
        if (Volatile.Read(ref _ended) == 0)
        {
            _gate.Release();
            // End ran between the check and the release, and found the gate taken.
            if (Volatile.Read(ref _ended) == 0 || !TryEnterGate())
            {
                return;
            }
        }

        DisposeResources();
    }

    // SDS-CMP-119 — Called only by the holder of the gate after End
    private void DisposeResources()
    {
        _sessionEnd.Dispose();
        _gate.Dispose();
    }

    /// <summary>
    /// One received event of an event item, waiting for the reader.
    /// </summary>
    /// <param name="InterfaceName">BrowseName of the Interface of the event item.</param>
    /// <param name="Fields">Event fields in the order of the <see cref="EventFilterFactory"/> field indexes.</param>
    /// <param name="Handled">Completed once the reader handled or skipped the event.</param>
    private readonly record struct QueuedEvent(string InterfaceName, ArrayOf<Variant> Fields, TaskCompletionSource Handled);

    /// <summary>
    /// Repeat discovery state of one Interface.
    /// </summary>
    private sealed class InterfaceWatch
    {
        /// <summary>Containers and their children found by the latest discovery.</summary>
        public volatile IReadOnlySet<NodeId> ContainerNodes = new HashSet<NodeId>();
    }
}
