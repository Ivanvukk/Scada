using System.Collections.Concurrent;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;

namespace Scada.OpcUaDeviceService.OpcUa.Euromap;

/// <summary>
/// EUROMAP 77 part of one OPC UA session. <see cref="OpcUaConnection"/> creates it only for a device
/// with interface profile <see cref="InterfaceProfile.Euromap77"/>, and it ends with the session.
/// </summary>
// SDS-EMAP-03 — Only starter of discovery and event items
internal sealed class EuromapSession
{
    // Cancelled when the session ends, so no discovery outlives its session.
    private readonly CancellationTokenSource _sessionEnd = new();
    // SDS-EMAP-28, SDS-EMAP-29 — IMM interface of each event and NodeVersion item
    private readonly ConcurrentDictionary<string, ImmWatch> _watchesByItemName = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<NodeId, ImmWatch> _watchesByImm = new();
    // SDS-EMAP-29 — NodeVersion items that delivered their first notification
    private readonly ConcurrentDictionary<string, byte> _notifiedItems = new(StringComparer.Ordinal);
    private ImmDiscovery? _discovery;
    private Func<ImmDiscoveryResult, CancellationToken, ValueTask>? _publish;
    private Action<Exception>? _logFailure;
    private Action? _logWatchRejected;

    /// <summary>
    /// Runs the first discovery in the background, adds the items that repeat it, and hands its result to <paramref name="publish"/>.
    /// </summary>
    /// <param name="discovery">Discovery over the established session.</param>
    /// <param name="subscription">Subscription of the session, for the event and NodeVersion items.</param>
    /// <param name="publish">Publishes a completed discovery result.</param>
    /// <param name="logFailure">The caller's log call for a failed discovery or publish.</param>
    /// <param name="logWatchRejected">The caller's log call for a model change or NodeVersion item the subscription refused.</param>
    /// <returns>A task that completes when the discovery and its publish have ended. It never faults.</returns>
    // SDS-EMAP-03, SDS-EMAP-22, SDS-EMAP-31 — Discover once per session, then publish
    internal Task StartDiscovery(ImmDiscovery discovery, ISubscription subscription, Func<ImmDiscoveryResult, CancellationToken, ValueTask> publish,
        Action<Exception> logFailure, Action logWatchRejected)
    {
        _discovery = discovery;
        _publish = publish;
        _logFailure = logFailure;
        _logWatchRejected = logWatchRejected;
        return Task.Run(() => RunDiscoveryAsync(subscription), CancellationToken.None);
    }

    /// <summary>
    /// Repeats the discovery of the IMM interface of an event item when a model change names a node of one of its containers.
    /// </summary>
    /// <param name="itemName">Name of the monitored item that delivered the event.</param>
    /// <param name="fields">Event fields, the Changes field of GeneralModelChangeEventType first.</param>
    /// <returns>A task that completes when the repeated discovery has ended, completed at once when none starts. It never faults.</returns>
    // SDS-EMAP-28 — Repeat when a model change names a container node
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
    /// Repeats the discovery of the IMM interface of a NodeVersion item on each change after its first notification.
    /// </summary>
    /// <param name="itemName">Name of the monitored item that delivered the value.</param>
    /// <returns>A task that completes when the repeated discovery has ended, completed at once when none starts. It never faults.</returns>
    // SDS-EMAP-29 — Repeat on each NodeVersion change after the first notification
    internal Task OnDataChange(string? itemName)
    {
        if (itemName is null || !_watchesByItemName.TryGetValue(itemName, out var watch) || _notifiedItems.TryAdd(itemName, 0))
        {
            return Task.CompletedTask;
        }

        return RepeatAsync(watch);
    }

    /// <summary>
    /// Ends the EUROMAP 77 part with its session and cancels a running discovery.
    /// </summary>
    // SDS-EMAP-03 — Discovery work ends with the session
    internal void End() => _sessionEnd.Cancel();

    /// <summary>
    /// Forgets a model change or NodeVersion item that the server rejected.
    /// </summary>
    /// <param name="itemName">Name of the rejected monitored item.</param>
    /// <returns><c>true</c> the first time for a model change or NodeVersion item of this session, otherwise <c>false</c>.</returns>
    // SDS-EMAP-127 — Server-rejected watch item reported once
    internal bool TryForgetRejectedWatch(string itemName) => _watchesByItemName.TryRemove(itemName, out _);

    // SDS-EMAP-124 — A failed discovery is logged and publishes nothing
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

    // SDS-EMAP-28, SDS-EMAP-29 — Event item and NodeVersion items per IMM interface
    private void AddItems(ISubscription subscription, ImmDiscoveryResult result)
    {
        foreach (var imm in result.ImmInterfaces)
        {
            var watch = new ImmWatch { ContainerNodes = imm.ContainerNodes };
            _watchesByImm[imm.NodeId] = watch;
            // SDS-EMAP-28 — One GeneralModelChangeEventType item on the IMM interface
            var eventItemName = "euromap77/ModelChange/" + imm.NodeId;
            if (subscription.TryAddMonitoredItem(eventItemName, imm.NodeId,
                options => options with { AttributeId = Attributes.EventNotifier, Filter = ModelChangeFilter() }, out _))
            {
                _watchesByItemName[eventItemName] = watch;
            }
            else
            {
                // SDS-EMAP-127 — Refused model change item logged
                _logWatchRejected!();
            }

            foreach (var nodeVersion in imm.NodeVersions)
            {
                // SDS-EMAP-29 — One data change item per container NodeVersion
                var itemName = "euromap77/NodeVersion/" + nodeVersion;
                if (subscription.TryAddMonitoredItem(itemName, nodeVersion, options => options with { AttributeId = Attributes.Value }, out _))
                {
                    _watchesByItemName[itemName] = watch;
                }
                else
                {
                    // SDS-EMAP-127 — Refused NodeVersion item logged
                    _logWatchRejected!();
                }
            }
        }
    }

    // SDS-EMAP-28 — Container nodes of the latest discovery
    private void UpdateWatches(ImmDiscoveryResult result)
    {
        foreach (var imm in result.ImmInterfaces)
        {
            if (_watchesByImm.TryGetValue(imm.NodeId, out var watch))
            {
                watch.ContainerNodes = imm.ContainerNodes;
            }
        }
    }

    // SDS-EMAP-28 — Changes field of GeneralModelChangeEventType events only
    private static EventFilter ModelChangeFilter()
    {
        var filter = new EventFilter();
        filter.AddSelectClause(ObjectTypeIds.GeneralModelChangeEventType, new QualifiedName(BrowseNames.Changes));
        var where = new ContentFilter();
        where.Push(FilterOperator.OfType, Variant.From(ObjectTypeIds.GeneralModelChangeEventType));
        filter.WhereClause = where;
        return filter;
    }

    // SDS-EMAP-28, SDS-EMAP-29, SDS-EMAP-30 — Repeat discovery, one at a time per IMM interface
    private Task RepeatAsync(ImmWatch watch)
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
    /// Repeat discovery state of one IMM interface.
    /// </summary>
    private sealed class ImmWatch
    {
        /// <summary>Lets one discovery of the IMM interface run at a time.</summary>
        // SDS-EMAP-30 — One SemaphoreSlim per IMM interface
        public SemaphoreSlim Gate { get; } = new(1, 1);

        /// <summary>Containers and their children found by the latest discovery.</summary>
        public volatile IReadOnlySet<NodeId> ContainerNodes = new HashSet<NodeId>();
    }
}
