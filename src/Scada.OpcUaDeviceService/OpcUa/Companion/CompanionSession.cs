using System.Collections.Concurrent;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;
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
    private readonly InterfaceDiscovery _discovery;
    private readonly Func<DiscoveryResult, CancellationToken, ValueTask> _publish;
    private readonly ILogger _logger;
    private readonly string _deviceName;
    // SDS-CMP-115 — 1 while a model change waits for one more discovery
    private int _pending;
    // SDS-CMP-119 — 1 once End has run
    private int _ended;

    /// <summary>
    /// Creates the companion part of a new session.
    /// </summary>
    /// <param name="profile">Companion profile of the device.</param>
    /// <param name="discovery">Discovery over the established session.</param>
    /// <param name="publish">Publishes a completed discovery result.</param>
    /// <param name="logger">Logger for failed and ended discoveries and refused watch items.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-CMP-04, SDS-CMP-118 — Profile, discovery, and publish callback fixed at construction
    internal CompanionSession(CompanionProfile profile, InterfaceDiscovery discovery, Func<DiscoveryResult, CancellationToken, ValueTask> publish,
        ILogger logger, string deviceName)
    {
        Profile = profile;
        _discovery = discovery;
        _publish = publish;
        _logger = logger;
        _deviceName = deviceName;
        _sessionEndToken = _sessionEnd.Token;
    }

    /// <summary>The companion profile of the device.</summary>
    // SDS-CMP-04 — Profile the session's discovery uses
    internal CompanionProfile Profile { get; }

    /// <summary>
    /// Runs the first discovery in the background, adds the items that repeat it, and hands its result to the publish callback.
    /// </summary>
    /// <param name="subscription">Subscription of the session, for the event and NodeVersion items.</param>
    /// <returns>A task that completes when the discovery, its publish, and any pending repeat have ended. It never faults.</returns>
    // SDS-CMP-06, SDS-CMP-28, SDS-CMP-41 — Discover once per session, then publish
    internal Task StartDiscovery(ISubscription subscription) => Task.Run(() => RunUnderGateAsync(subscription), CancellationToken.None);

    /// <summary>
    /// Repeats the discovery of the Interface of an event item when a model change names a node of one of its containers.
    /// </summary>
    /// <param name="itemName">Name of the monitored item that delivered the event.</param>
    /// <param name="fields">Event fields, the Changes field of GeneralModelChangeEventType first.</param>
    /// <returns>A task that completes when the discoveries it ran have ended, at once when another discovery takes the rerun. It never faults.</returns>
    // SDS-CMP-36 — Repeat when a model change names a container node
    internal Task OnEvent(string? itemName, ArrayOf<Variant> fields)
    {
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
            return;
        }

        try
        {
            if (subscription is not null)
            {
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

    // SDS-CMP-42 — Failed discovery or publish at Error
    private void LogFailure(Exception exception)
        => _logger.LogError(exception, "Discovery of the IMM interfaces of device {DeviceName} failed", _deviceName);

    // SDS-CMP-36, SDS-CMP-37 — Event item and NodeVersion items per Interface
    private void AddItems(ISubscription subscription, DiscoveryResult result)
    {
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
        }
    }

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
    /// Repeat discovery state of one Interface.
    /// </summary>
    private sealed class InterfaceWatch
    {
        /// <summary>Containers and their children found by the latest discovery.</summary>
        public volatile IReadOnlySet<NodeId> ContainerNodes = new HashSet<NodeId>();
    }
}
