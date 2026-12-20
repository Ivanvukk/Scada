using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa.Euromap;

/// <summary>
/// Finds the IMM interfaces under the DeviceSet object of one session, with their MachineInformation and placeholder instances,
/// and reads the facets of the server.
/// </summary>
/// <param name="views">View services of the session.</param>
/// <param name="attributes">Attribute services of the session.</param>
/// <param name="typeTree">Type tree of the session's node cache.</param>
/// <param name="namespaceUris">Namespace table of the session.</param>
internal sealed class ImmDiscovery(
    IViewServiceSetClientMethods views,
    IAttributeServiceSetClientMethods attributes,
    IAsyncTypeTable typeTree,
    NamespaceTable namespaceUris)
{
    /// <summary>
    /// Runs one discovery over the session.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The facets of the server and every IMM interface found.</returns>
    // SDS-EMAP-22 — Browse the DeviceSet children on each session
    public async Task<ImmDiscoveryResult> DiscoverAsync(CancellationToken cancellationToken)
    {
        var facets = await ReadFacetsAsync(cancellationToken);
        var immInterfaces = new List<ImmInfo>();
        foreach (var child in await BrowseChildrenAsync(ExpandedNodeId.ToNodeId(EuromapIds.DeviceSet, namespaceUris), cancellationToken))
        {
            // SDS-EMAP-119 — A subtype of IMM_MES_InterfaceType qualifies
            if (await IsTypeOfAsync(child, EuromapIds.ImmMesInterfaceType, cancellationToken))
            {
                immInterfaces.Add(await ReadImmAsync(child, cancellationToken));
            }
        }

        return new ImmDiscoveryResult(facets, immInterfaces);
    }

    private async Task<ImmInfo> ReadImmAsync(ReferenceDescription imm, CancellationToken cancellationToken)
    {
        var immNode = ExpandedNodeId.ToNodeId(imm.NodeId, namespaceUris);
        var properties = EuromapIds.MachineInformationProperties;
        var paths = new List<(NodeId Start, (string? NamespaceUri, string Name)[] Elements)>(properties.Length + 3);
        foreach (var property in properties)
        {
            paths.Add((immNode, [EuromapIds.MachineInformation, property]));
        }

        paths.Add((immNode, [EuromapIds.Moulds]));
        paths.Add((immNode, [EuromapIds.InjectionUnits]));
        paths.Add((immNode, [EuromapIds.PowerUnits]));
        var targets = await TranslateAsync(paths, cancellationToken);

        var machineInformation = await ReadMachineInformationAsync(targets.AsSpan(0, properties.Length).ToArray(), cancellationToken);
        var containerNodes = new HashSet<NodeId>();
        var nodeVersions = new List<NodeId>();
        // SDS-EMAP-122 — Placeholder instances by the type of each container child
        var moulds = await PlaceholdersAsync(targets[properties.Length], EuromapIds.MouldType, containerNodes, nodeVersions, cancellationToken);
        var injectionUnits = await PlaceholdersAsync(targets[properties.Length + 1], EuromapIds.InjectionUnitType, containerNodes, nodeVersions,
            cancellationToken);
        var powerUnits = await PlaceholdersAsync(targets[properties.Length + 2], EuromapIds.PowerUnitType, containerNodes, nodeVersions,
            cancellationToken);
        var presentMoulds = await PresentAsync(moulds, EuromapIds.MouldIsPresent, cancellationToken);
        var presentInjectionUnits = await PresentAsync(injectionUnits, EuromapIds.InjectionUnitIsPresent, cancellationToken);
        var temperatureZones = new List<string>();
        await AddTemperatureZonesAsync(presentInjectionUnits, EuromapIds.InjectionUnitTemperatureZones, temperatureZones, cancellationToken);
        await AddTemperatureZonesAsync(presentMoulds, EuromapIds.MouldTemperatureZones, temperatureZones, cancellationToken);

        return new ImmInfo(
            immNode,
            imm.BrowseName.Name ?? string.Empty,
            machineInformation,
            Names(presentMoulds),
            Names(presentInjectionUnits),
            Names(powerUnits),
            temperatureZones)
        {
            ContainerNodes = containerNodes,
            NodeVersions = nodeVersions
        };
    }

    private static List<string> Names(List<ReferenceDescription> instances) => instances.ConvertAll(i => i.BrowseName.Name ?? string.Empty);

    // SDS-EMAP-24, SDS-EMAP-120 — Read each property that resolves and reads Good
    private async Task<Dictionary<string, object?>> ReadMachineInformationAsync(NodeId[] propertyNodes, CancellationToken cancellationToken)
    {
        var values = await ReadValuesAsync(propertyNodes, cancellationToken);
        var machineInformation = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is { } value && StatusCode.IsGood(value.StatusCode) && TryConvertProperty(value.WrappedValue, out var converted))
            {
                machineInformation[EuromapIds.MachineInformationProperties[i].Name] = converted;
            }
        }

        return machineInformation;
    }

    /// <summary>
    /// Converts a property value to a JSON value, choosing the tag data type from the value's built-in type.
    /// </summary>
    /// <param name="value">Value as read from the server.</param>
    /// <param name="result">Converted value.</param>
    /// <returns><c>false</c> on a conversion failure.</returns>
    // SDS-EMAP-121 — Property value mapped by built-in type
    internal static bool TryConvertProperty(Variant value, out object? result)
    {
        var dataType = value.TypeInfo.ValueRank != ValueRanks.Scalar || value.TypeInfo.BuiltInType == BuiltInType.ExtensionObject
            ? DataType.Json
            : value.TypeInfo.BuiltInType switch
            {
                BuiltInType.Boolean => DataType.Boolean,
                >= BuiltInType.SByte and <= BuiltInType.UInt64 => DataType.Int64,
                BuiltInType.Float => DataType.Float,
                BuiltInType.Double => DataType.Double,
                _ => DataType.String
            };
        return TagValueConverter.TryConvert(value, dataType, out result);
    }

    // SDS-EMAP-122 — Container children of a placeholder subtype
    private async Task<List<ReferenceDescription>> PlaceholdersAsync(NodeId container, ExpandedNodeId placeholderType, HashSet<NodeId> containerNodes,
        List<NodeId> nodeVersions, CancellationToken cancellationToken)
    {
        var placeholders = new List<ReferenceDescription>();
        // SDS-EMAP-28 — Container and its children for the model change check
        if (!container.IsNull)
        {
            containerNodes.Add(container);
        }

        foreach (var child in await BrowseChildrenAsync(container, cancellationToken))
        {
            var childNode = ExpandedNodeId.ToNodeId(child.NodeId, namespaceUris);
            // SDS-EMAP-28 — A child of a container for the model change check
            containerNodes.Add(childNode);
            // SDS-EMAP-29 — NodeVersion property of the container
            if (child.BrowseName == EuromapIds.NodeVersion)
            {
                nodeVersions.Add(childNode);
            }
            else if (await IsTypeOfAsync(child, placeholderType, cancellationToken))
            {
                placeholders.Add(child);
            }
        }

        return placeholders;
    }

    // SDS-EMAP-123 — Temperature zones of each present unit, named unit/zone
    private async Task AddTemperatureZonesAsync(List<ReferenceDescription> units, (string? NamespaceUri, string Name) temperatureZones,
        List<string> zones, CancellationToken cancellationToken)
    {
        var paths = units.ConvertAll(u => (ExpandedNodeId.ToNodeId(u.NodeId, namespaceUris), new[] { temperatureZones }));
        var zoneContainers = await TranslateAsync(paths, cancellationToken);
        for (var i = 0; i < units.Count; i++)
        {
            foreach (var zone in await BrowseChildrenAsync(zoneContainers[i], cancellationToken))
            {
                if (await IsTypeOfAsync(zone, EuromapIds.TemperatureZoneType, cancellationToken))
                {
                    zones.Add(units[i].BrowseName.Name + "/" + zone.BrowseName.Name);
                }
            }
        }
    }

    // SDS-EMAP-26 — Drop the instances whose IsPresent value is false
    private async Task<List<ReferenceDescription>> PresentAsync(List<ReferenceDescription> instances, (string? NamespaceUri, string Name) isPresent,
        CancellationToken cancellationToken)
    {
        var paths = instances.ConvertAll(i => (ExpandedNodeId.ToNodeId(i.NodeId, namespaceUris), new[] { isPresent }));
        var values = await ReadValuesAsync(await TranslateAsync(paths, cancellationToken), cancellationToken);
        var present = new List<ReferenceDescription>(instances.Count);
        for (var i = 0; i < instances.Count; i++)
        {
            var notPresent = values[i] is { } value && StatusCode.IsGood(value.StatusCode)
                && value.WrappedValue.TryGetValue(out bool isPresentValue) && !isPresentValue;
            if (!notPresent)
            {
                present.Add(instances[i]);
            }
        }

        return present;
    }

    // SDS-EMAP-27 — Facet flags from ServerProfileArray
    private async Task<FacetSet> ReadFacetsAsync(CancellationToken cancellationToken)
    {
        var values = await ReadValuesAsync([VariableIds.Server_ServerCapabilities_ServerProfileArray], cancellationToken);
        if (values[0] is not { } value || !StatusCode.IsGood(value.StatusCode) || !value.WrappedValue.TryGetValue(out ArrayOf<string> profiles))
        {
            return new FacetSet(false, false, false);
        }

        var span = profiles.Span;
        return new FacetSet(
            span.Contains(EuromapIds.BasicFacet),
            span.Contains(EuromapIds.JobsFacet),
            span.Contains(EuromapIds.ProductionDatasetManagementFacet));
    }

    // SDS-EMAP-119 — Subtype test over the node cache type tree
    private async ValueTask<bool> IsTypeOfAsync(ReferenceDescription reference, ExpandedNodeId type, CancellationToken cancellationToken)
    {
        var typeDefinition = ExpandedNodeId.ToNodeId(reference.TypeDefinition, namespaceUris);
        var typeId = ExpandedNodeId.ToNodeId(type, namespaceUris);
        return !typeDefinition.IsNull && !typeId.IsNull && await typeTree.IsTypeOfAsync(typeDefinition, typeId, cancellationToken);
    }

    private async Task<List<ReferenceDescription>> BrowseChildrenAsync(NodeId node, CancellationToken cancellationToken)
    {
        var children = new List<ReferenceDescription>();
        if (node.IsNull)
        {
            return children;
        }

        var browse = new BrowseDescription
        {
            NodeId = node,
            BrowseDirection = BrowseDirection.Forward,
            ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
            IncludeSubtypes = true,
            ResultMask = (uint)(BrowseResultMask.BrowseName | BrowseResultMask.TypeDefinition)
        };
        var response = await views.BrowseAsync(null!, null!, 0, new[] { browse }, cancellationToken);
        var result = response.Results[0];
        if (StatusCode.IsGood(result.StatusCode))
        {
            children.AddRange(result.References.Span);
        }

        return children;
    }

    /// <summary>
    /// Translates each path to its one target node.
    /// </summary>
    /// <returns>One node per path, <see cref="NodeId.Null"/> where the path does not lead to exactly one node.</returns>
    private async Task<NodeId[]> TranslateAsync(List<(NodeId Start, (string? NamespaceUri, string Name)[] Elements)> paths,
        CancellationToken cancellationToken)
    {
        var targets = new NodeId[paths.Count];
        Array.Fill(targets, NodeId.Null);
        var browsePaths = new List<BrowsePath>(paths.Count);
        var indexes = new List<int>(paths.Count);
        for (var i = 0; i < paths.Count; i++)
        {
            if (!paths[i].Start.IsNull && TagAddressResolver.BuildRelativePath(paths[i].Elements, namespaceUris, 0) is { } relativePath)
            {
                browsePaths.Add(new BrowsePath { StartingNode = paths[i].Start, RelativePath = relativePath });
                indexes.Add(i);
            }
        }

        if (browsePaths.Count == 0)
        {
            return targets;
        }

        var response = await views.TranslateBrowsePathsToNodeIdsAsync(null!, browsePaths.ToArray(), cancellationToken);
        for (var i = 0; i < indexes.Count; i++)
        {
            var result = response.Results[i];
            if (StatusCode.IsGood(result.StatusCode) && result.Targets.Count == 1)
            {
                targets[indexes[i]] = ExpandedNodeId.ToNodeId(result.Targets[0].TargetId, namespaceUris);
            }
        }

        return targets;
    }

    /// <summary>
    /// Reads the Value attribute of each node in one call.
    /// </summary>
    /// <returns>One data value per node, <c>null</c> for a null node.</returns>
    private async Task<DataValue?[]> ReadValuesAsync(NodeId[] nodes, CancellationToken cancellationToken)
    {
        var values = new DataValue?[nodes.Length];
        var reads = new List<ReadValueId>(nodes.Length);
        var indexes = new List<int>(nodes.Length);
        for (var i = 0; i < nodes.Length; i++)
        {
            if (!nodes[i].IsNull)
            {
                reads.Add(new ReadValueId { NodeId = nodes[i], AttributeId = Attributes.Value });
                indexes.Add(i);
            }
        }

        if (reads.Count == 0)
        {
            return values;
        }

        var response = await attributes.ReadAsync(null!, 0, TimestampsToReturn.Neither, reads.ToArray(), cancellationToken);
        for (var i = 0; i < indexes.Count; i++)
        {
            values[indexes[i]] = response.Results[i];
        }

        return values;
    }
}
