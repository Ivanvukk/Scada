using System.Collections.Concurrent;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// Companion part of one OPC UA session. <see cref="OpcUaConnection"/> creates it only for a device
/// whose interface profile is not <see cref="InterfaceProfile.None"/>, and it ends with the session.
/// </summary>
/// <param name="profile">Companion profile of the device.</param>
// SDS-CMP-06 — Only starter of discovery and event items
internal sealed class CompanionSession(CompanionProfile profile)
{
    // Cancelled when the session ends, so no discovery outlives its session.
    private readonly CancellationTokenSource _sessionEnd = new();
    // SDS-CMP-36, SDS-CMP-37 — Interface of each event and NodeVersion item
    private readonly ConcurrentDictionary<string, InterfaceWatch> _watchesByItemName = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<NodeId, InterfaceWatch> _watchesByInterface = new();
    // SDS-CMP-37 — NodeVersion items that delivered their first notification
    private readonly ConcurrentDictionary<string, byte> _notifiedItems = new(StringComparer.Ordinal);
    private InterfaceDiscovery? _discovery;
    private Func<DiscoveryResult, CancellationToken, ValueTask>? _publish;
    private Action<Exception>? _logFailure;
    private Action? _logWatchRejected;

    /// <summary>The companion profile of the device.</summary>
    // SDS-CMP-04 — Profile the session's discovery uses
    internal CompanionProfile Profile { get; } = profile;

    /// <summary>
    /// Runs the first discovery in the background, adds the items that repeat it, and hands its result to <paramref name="publish"/>.
    /// </summary>
    /// <param name="discovery">Discovery over the established session.</param>
    /// <param name="subscription">Subscription of the session, for the event and NodeVersion items.</param>
    /// <param name="publish">Publishes a completed discovery result.</param>
    /// <param name="logFailure">The caller's log call for a failed discovery or publish.</param>
    /// <param name="logWatchRejected">The caller's log call for a model change or NodeVersion item the subscription refused.</param>
    /// <returns>A task that completes when the discovery and its publish have ended. It never faults.</returns>
    // SDS-CMP-06, SDS-CMP-28, SDS-CMP-41 — Discover once per session, then publish
    internal Task StartDiscovery(InterfaceDiscovery discovery, ISubscription subscription, Func<DiscoveryResult, CancellationToken, ValueTask> publish,
        Action<Exception> logFailure, Action logWatchRejected)
    {
        _discovery = discovery;
        _publish = publish;
        _logFailure = logFailure;
        _logWatchRejected = logWatchRejected;
        return Task.Run(() => RunDiscoveryAsync(subscription), CancellationToken.None);
    }

    /// <summary>
    /// Repeats the discovery of the Interface of an event item when a model change names a node of one of its containers.
    /// </summary>
    /// <param name="itemName">Name of the monitored item that delivered the event.</param>
    /// <param name="fields">Event fields, the Changes field of GeneralModelChangeEventType first.</param>
    /// <returns>A task that completes when the repeated discovery has ended, completed at once when none starts. It never faults.</returns>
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
                return RepeatAsync(watch);
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Repeats the discovery of the Interface of a NodeVersion item on each change after its first notification.
    /// </summary>
    /// <param name="itemName">Name of the monitored item that delivered the value.</param>
    /// <returns>A task that completes when the repeated discovery has ended, completed at once when none starts. It never faults.</returns>
    // SDS-CMP-37 — Repeat on each NodeVersion change after the first notification
    internal Task OnDataChange(string? itemName)
    {
        if (itemName is null || !_watchesByItemName.TryGetValue(itemName, out var watch) || _notifiedItems.TryAdd(itemName, 0))
        {
            return Task.CompletedTask;
        }

        return RepeatAsync(watch);
    }

    /// <summary>
    /// Ends the companion part with its session and cancels a running discovery.
    /// </summary>
    // SDS-CMP-06 — Discovery work ends with the session
    internal void End() => _sessionEnd.Cancel();

    /// <summary>
    /// Forgets a model change or NodeVersion item that the server rejected.
    /// </summary>
    /// <param name="itemName">Name of the rejected monitored item.</param>
    /// <returns><c>true</c> the first time for a model change or NodeVersion item of this session, otherwise <c>false</c>.</returns>
    // SDS-CMP-40 — Server-rejected watch item reported once
    internal bool TryForgetRejectedWatch(string itemName) => _watchesByItemName.TryRemove(itemName, out _);

    // SDS-CMP-42 — A failed discovery is logged and publishes nothing
    private async Task RunDiscoveryAsync(ISubscription? subscription)
    {
        var sessionEnd = _sessionEnd.Token;
        try
        {
            var result = await _discovery!.DiscoverAsync(sessionEnd);
            if (subscription is not null)
            {
                AddItems(subscription, result);
            }
            else
            {
                UpdateWatches(result);
            }

            await _publish!(result, sessionEnd);
        }
        catch (OperationCanceledException) when (sessionEnd.IsCancellationRequested)
        {
            // The session ended.
        }
        // SDS-OPC-141 — A failed discovery is logged, never rethrown
        catch (Exception ex)
        {
            _logFailure!(ex);
        }
    }

    // SDS-CMP-36, SDS-CMP-37 — Event item and NodeVersion items per Interface
    private void AddItems(ISubscription subscription, DiscoveryResult result)
    {
        foreach (var info in result.Interfaces)
        {
            var watch = new InterfaceWatch { ContainerNodes = info.ContainerNodes };
            _watchesByInterface[info.NodeId] = watch;
            // SDS-CMP-36 — One GeneralModelChangeEventType item on the Interface
            var eventItemName = "euromap77/ModelChange/" + info.NodeId;
            if (subscription.TryAddMonitoredItem(eventItemName, info.NodeId,
                options => options with { AttributeId = Attributes.EventNotifier, Filter = ModelChangeFilter() }, out _))
            {
                _watchesByItemName[eventItemName] = watch;
            }
            else
            {
                // SDS-CMP-40 — Refused model change item logged
                _logWatchRejected!();
            }

            foreach (var nodeVersion in info.NodeVersions)
            {
                // SDS-CMP-37 — One data change item per container NodeVersion
                var itemName = "euromap77/NodeVersion/" + nodeVersion;
                if (subscription.TryAddMonitoredItem(itemName, nodeVersion, options => options with { AttributeId = Attributes.Value }, out _))
                {
                    _watchesByItemName[itemName] = watch;
                }
                else
                {
                    // SDS-CMP-40 — Refused NodeVersion item logged
                    _logWatchRejected!();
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

    // SDS-CMP-36, SDS-CMP-37, SDS-CMP-38 — Repeat discovery, one at a time per Interface
    private Task RepeatAsync(InterfaceWatch watch)
    {
        var sessionEnd = _sessionEnd.Token;
        return Task.Run(async () =>
        {
            try
            {
                await watch.Gate.WaitAsync(sessionEnd);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await RunDiscoveryAsync(null);
            }
            finally
            {
                watch.Gate.Release();
            }
        }, CancellationToken.None);
    }

    /// <summary>
    /// Repeat discovery state of one Interface.
    /// </summary>
    private sealed class InterfaceWatch
    {
        /// <summary>Lets one discovery of the Interface run at a time.</summary>
        // SDS-CMP-38 — One SemaphoreSlim per Interface
        public SemaphoreSlim Gate { get; } = new(1, 1);

        /// <summary>Containers and their children found by the latest discovery.</summary>
        public volatile IReadOnlySet<NodeId> ContainerNodes = new HashSet<NodeId>();
    }
}
