using System.Collections.Concurrent;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;
using IMonitoredItemCollection = Opc.Ua.Client.Subscriptions.MonitoredItems.IMonitoredItemCollection;
using MonitoredItemOptions = Opc.Ua.Client.Subscriptions.MonitoredItems.MonitoredItemOptions;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// The monitored tags of one OPC UA session: the tag diff and its caches, the per-tag add routine, and the tag lookups
/// of the notification callbacks and the write path.
/// </summary>
/// <param name="namespaceUris">Namespace table of the session, for <c>nsu=</c> addresses and browse paths.</param>
/// <param name="views">View services of the session, for browse path resolution and the value kinds.</param>
/// <param name="attributes">Attribute services of the session, for the output data types and the value kinds.</param>
/// <param name="typeTree">Type tree of the session, for the output data types and the analog item test.</param>
/// <param name="readValueKinds">Whether value kinds and analog items are read, which is when the interface profile is not None.</param>
/// <param name="settings">OPC UA settings of the device.</param>
/// <param name="deviceName">Name of the device, for the log.</param>
/// <param name="pipeline">Pipeline that processes and publishes the tag values.</param>
/// <param name="unknownItem">Called with the item name of a value that belongs to no monitored tag.</param>
/// <param name="logger">Logger of the connection.</param>
// SDS-OPC-369, SDS-OPC-370, SDS-OPC-371 — Per-session tag diff, caches, add routine, reads
internal sealed class MonitoredTags(
    NamespaceTable namespaceUris,
    IViewServiceSetClientMethods views,
    IAttributeServiceSetClientMethods attributes,
    IAsyncTypeTable typeTree,
    bool readValueKinds,
    OpcUaSettings? settings,
    string deviceName,
    TagValuePipeline pipeline,
    Action<string?> unknownItem,
    ILogger logger)
{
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
    private readonly ConcurrentDictionary<string, AnalogItem> _analogItems = new();
    // SDS-CMP-109 — Resolved NodeId of each tag, by tag id
    private readonly ConcurrentDictionary<Guid, NodeId> _nodeIds = new();

    /// <summary>
    /// Built-in server data type of each Output tag whose DataType attribute was read, by tag id.
    /// </summary>
    // SDS-OPC-114 — Output data types read before Connected
    internal IReadOnlyDictionary<Guid, BuiltInType> OutputDataTypes => _outputDataTypes;

    /// <summary>
    /// Snapshot of the analog items of the active tags of the session.
    /// </summary>
    // SDS-CMP-55 — Analog items handed to the discovery result publisher
    internal IReadOnlyList<AnalogItem> AnalogItems => [.. _analogItems.Values];

    /// <summary>
    /// Number of monitored tags.
    /// </summary>
    internal int Count => _tagsByItemName.Count;

    /// <summary>
    /// Returns the NodeId that <see cref="AddTagAsync"/> resolved for a tag.
    /// </summary>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="nodeId">The stored NodeId.</param>
    /// <returns><c>true</c> when a NodeId is stored for the tag.</returns>
    // SDS-CMP-109 — Stored NodeId for the write path
    internal bool TryGetNodeId(Guid tagId, out NodeId nodeId) => _nodeIds.TryGetValue(tagId, out nodeId);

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
            // SDS-CMP-109 — A removed or changed tag drops its NodeId
            _nodeIds.TryRemove(current.Id, out _);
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
            // SDS-CMP-109 — A removed or changed tag drops its NodeId
            _nodeIds.TryRemove(current.Id, out _);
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

    // SDS-OPC-374 — Monitored and processed Tag properties as one record
    private readonly record struct MonitoredProperties(string Address, int ScanRate, double Deadband, Scada.Domain.Tags.DataType DataType, TagType TagType,
        double? RawMin, double? RawMax, double? ScaledMin, double? ScaledMax, string Name);

    // SDS-OPC-33, SDS-OPC-374 — A changed tag differs in its record projection
    private static bool IsChanged(Tag current, Tag next) => Project(current) != Project(next);

    private static MonitoredProperties Project(Tag tag)
        => new(tag.Address, tag.ScanRate, tag.Deadband, tag.DataType, tag.TagType, tag.RawMin, tag.RawMax, tag.ScaledMin, tag.ScaledMax, tag.Name);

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
            OpcUaLog.TagInvalid(logger, deviceName, tag.Name, tag.Id, reason);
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
                nodeId = TagAddressResolver.Resolve(tag.Address, namespaceUris);
            }
        }
        catch (Exception ex)
        {
            OpcUaLog.TagAddressInvalid(logger, ex, deviceName, tag.Name, tag.Id, tag.Address);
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
            // SDS-CMP-117 — Failed resolution is a tag error, except connection loss
            try
            {
                // SDS-CMP-25 — Resolved on every add
                nodeId = await NodeReader.ResolveBrowsePathAsync(views, namespaceUris, parsed.ImmName, parsed.Elements, cancellationToken);
            }
            catch (Exception ex) when (!OpcUaMapper.IsConnectionLost(ex))
            {
                logger.LogError(ex, "Resolving the browse path of device {DeviceName} tag {TagName} ({TagId}) failed", deviceName, tag.Name, tag.Id);
                PublishTagError(tag);
                return;
            }

            // SDS-CMP-26, SDS-CMP-27, SDS-CMP-19 — Unresolved browse path: log, tag-error path, return
            if (nodeId.IsNull)
            {
                OpcUaLog.BrowsePathNotResolved(logger, tag.Name, tag.Id, tag.Address);
                PublishTagError(tag);
                return;
            }
        }

        // SDS-CMP-109 — NodeId kept for the write path
        if (!nodeId.IsNull)
        {
            _nodeIds[tag.Id] = nodeId;
        }

        await ReadOutputDataTypeAsync(tag, nodeId, cancellationToken);
        await ReadValueKindAsync(tag, nodeId, cancellationToken);

        // SDS-OPC-72 — Monitor the parsed NodeId
        if (subscription.TryAddMonitoredItem(ItemName(tag), nodeId, options => ItemOptions(options, tag, settings), out _))
        {
            TrackTag(tag);
        }
        else
        {
            // SDS-OPC-276, SDS-OPC-277 — Refused item is logged and goes to the tag-error path
            OpcUaLog.MonitoredItemRejected(logger, deviceName, tag.Name, tag.Id, StatusCodes.BadMonitoredItemIdInvalid);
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
        if (tag.TagType != TagType.Output)
        {
            return;
        }

        // SDS-OPC-141 — A failed read is logged, the tag stays monitored
        try
        {
            var read = new ReadValueId { NodeId = nodeId, AttributeId = Attributes.DataType };
            var response = await attributes.ReadAsync(null!, 0, TimestampsToReturn.Neither, new[] { read }, cancellationToken);
            var result = response.Results[0];
            if (StatusCode.IsGood(result.StatusCode) && result.WrappedValue.TryGetValue(out NodeId dataTypeId)
                && TypeInfo.GetBuiltInType(dataTypeId, typeTree.AsTypeTable()) is var builtInType and not BuiltInType.Null)
            {
                _outputDataTypes[tag.Id] = builtInType;
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Reading the data type of device {DeviceName} tag {TagName} ({TagId}) failed", deviceName, tag.Name, tag.Id);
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
        if (!readValueKinds)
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
            logger.LogError(ex, "Reading the value kind of device {DeviceName} tag {TagName} ({TagId}) failed", deviceName, tag.Name, tag.Id);
        }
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

    /// <summary>
    /// Processes the values of one data change notification and queues them for the value reader.
    /// </summary>
    /// <param name="changes">Values of the notification.</param>
    /// <param name="sequenceNumber">Sequence number of the notification, for the log.</param>
    /// <param name="publishTime">Publish time of the notification.</param>
    /// <param name="receivedAt">UTC time at which the notification was received.</param>
    // SDS-OPC-197 — No I/O, no await, no lock
    internal void ProcessValues(ReadOnlySpan<DataValueChange> changes, uint sequenceNumber, DateTime publishTime, DateTime receivedAt)
    {
        for (var i = 0; i < changes.Length; i++)
        {
            // SDS-OPC-138 — Each value in its own try/catch
            try
            {
                ProcessValue(changes[i].MonitoredItem?.Name, changes[i].Value, publishTime, receivedAt);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Processing value {Index} of notification {SequenceNumber} of device {DeviceName} failed", i, sequenceNumber, deviceName);
            }
        }
    }

    // SDS-OPC-91, SDS-OPC-99 — Process, then queue for the value reader
    private void ProcessValue(string? itemName, DataValue value, DateTime publishTime, DateTime receivedAt)
    {
        if (!_tagsByItemName.TryGetValue(itemName ?? string.Empty, out var tag))
        {
            unknownItem(itemName);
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
                OpcUaLog.MonitoredItemRejected(logger, deviceName, tag.Name, tag.Id, error.StatusCode);
                PublishTagError(tag);
                (rejected ??= []).Add(item.ClientHandle);
            }
        }

        // SDS-OPC-288 — A rejected item leaves the subscription
        foreach (var clientHandle in rejected ?? [])
        {
            items.TryRemove(clientHandle);
        }
    }
}
