using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// Finds the Interfaces of one profile under the DeviceSet object of one session, with their identification and placeholder instances,
/// and reads the facets of the server.
/// </summary>
/// <param name="profile">Companion profile whose names the discovery uses.</param>
/// <param name="views">View services of the session.</param>
/// <param name="attributes">Attribute services of the session.</param>
/// <param name="typeTree">Type tree of the session's node cache.</param>
/// <param name="namespaceUris">Namespace table of the session.</param>
internal sealed class InterfaceDiscovery(
    CompanionProfile profile,
    IViewServiceSetClientMethods views,
    IAttributeServiceSetClientMethods attributes,
    IAsyncTypeTable typeTree,
    NamespaceTable namespaceUris)
{
    /// <summary>BrowseName of the NodeVersion property of a container (OPC 10000-3).</summary>
    // SDS-CMP-37 — NodeVersion of a container
    internal static readonly QualifiedName NodeVersion = new(BrowseNames.NodeVersion);

    /// <summary>
    /// Runs one discovery over the session.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The facets of the server and every Interface found.</returns>
    // SDS-CMP-28 — Browse the DeviceSet children on each session
    public async Task<DiscoveryResult> DiscoverAsync(CancellationToken cancellationToken)
    {
        var facets = await ReadFacetsAsync(cancellationToken);
        var interfaces = new List<InterfaceInfo>();
        foreach (var child in await BrowseChildrenAsync(ExpandedNodeId.ToNodeId(profile.DeviceSet, namespaceUris), cancellationToken))
        {
            // SDS-CMP-29 — A subtype of the profile's interface type qualifies
            if (await IsTypeOfAsync(child, profile.InterfaceType, cancellationToken))
            {
                interfaces.Add(await ReadInterfaceAsync(child, cancellationToken));
            }
        }

        return new DiscoveryResult(facets, interfaces);
    }

    private async Task<InterfaceInfo> ReadInterfaceAsync(ReferenceDescription reference, CancellationToken cancellationToken)
    {
        var interfaceNode = ExpandedNodeId.ToNodeId(reference.NodeId, namespaceUris);
        var properties = profile.IdentificationProperties;
        var containers = profile.Containers;
        var paths = new List<(NodeId Start, (string? NamespaceUri, string Name)[] Elements)>(properties.Count + containers.Count);
        foreach (var property in properties)
        {
            paths.Add((interfaceNode, [profile.Identification, property]));
        }

        foreach (var container in containers)
        {
            paths.Add((interfaceNode, [container.Name]));
        }

        var targets = await TranslateAsync(paths, cancellationToken);

        var identification = await ReadIdentificationAsync(targets.AsSpan(0, properties.Count).ToArray(), cancellationToken);
        var containerNodes = new HashSet<NodeId>();
        var nodeVersions = new List<NodeId>();
        var instances = new List<ReferenceDescription>[containers.Count];
        for (var i = 0; i < containers.Count; i++)
        {
            // SDS-CMP-33 — Placeholder instances by the type of each container child
            instances[i] = await PlaceholdersAsync(targets[properties.Count + i], containers[i].PlaceholderType, containerNodes, nodeVersions,
                cancellationToken);
        }

        var placeholders = new Dictionary<string, IReadOnlyList<string>>(containers.Count, StringComparer.Ordinal);
        var nestedPlaceholders = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        for (var i = 0; i < containers.Count; i++)
        {
            if (containers[i].IsPresent is { } isPresent)
            {
                instances[i] = await PresentAsync(instances[i], isPresent, cancellationToken);
            }

            placeholders[containers[i].Name.Name] = Names(instances[i]);
        }

        for (var i = 0; i < containers.Count; i++)
        {
            if (containers[i].Nested is { } nested)
            {
                nestedPlaceholders[containers[i].Name.Name] = await NestedAsync(instances[i], nested, cancellationToken);
            }
        }

        return new InterfaceInfo(interfaceNode, reference.BrowseName.Name ?? string.Empty, identification, placeholders, nestedPlaceholders)
        {
            ContainerNodes = containerNodes,
            NodeVersions = nodeVersions
        };
    }

    private static List<string> Names(List<ReferenceDescription> instances) => instances.ConvertAll(i => i.BrowseName.Name ?? string.Empty);

    // SDS-CMP-30, SDS-CMP-31 — Read each property that resolves and reads Good
    private async Task<Dictionary<string, object?>> ReadIdentificationAsync(NodeId[] propertyNodes, CancellationToken cancellationToken)
    {
        var values = await ReadValuesAsync(propertyNodes, cancellationToken);
        var identification = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is { } value && StatusCode.IsGood(value.StatusCode) && TryConvertProperty(value.WrappedValue, out var converted))
            {
                identification[profile.IdentificationProperties[i].Name] = converted;
            }
        }

        return identification;
    }

    /// <summary>
    /// Converts a property value to a JSON value, choosing the tag data type from the value's built-in type.
    /// </summary>
    /// <param name="value">Value as read from the server.</param>
    /// <param name="result">Converted value.</param>
    /// <returns><c>false</c> on a conversion failure.</returns>
    // SDS-CMP-32 — Property value mapped by built-in type
    internal static bool TryConvertProperty(Variant value, out object? result)
    {
        var dataType = value.TypeInfo.ValueRank != ValueRanks.Scalar || value.TypeInfo.BuiltInType == BuiltInType.ExtensionObject
            ? DataType.Json
            : value.TypeInfo.BuiltInType switch
            {
                BuiltInType.Boolean => DataType.Boolean,
                // SDS-CMP-139 — UInt64 keeps values above long.MaxValue
                BuiltInType.UInt64 => DataType.UInt64,
                >= BuiltInType.SByte and <= BuiltInType.Int64 => DataType.Int64,
                BuiltInType.Float => DataType.Float,
                BuiltInType.Double => DataType.Double,
                _ => DataType.String
            };
        return TagValueConverter.TryConvert(value, dataType, out result);
    }

    // SDS-CMP-33 — Container children of a placeholder subtype
    private async Task<List<ReferenceDescription>> PlaceholdersAsync(NodeId container, ExpandedNodeId placeholderType, HashSet<NodeId> containerNodes,
        List<NodeId> nodeVersions, CancellationToken cancellationToken)
    {
        var placeholders = new List<ReferenceDescription>();
        // SDS-CMP-36 — Container and its children for the model change check
        if (!container.IsNull)
        {
            containerNodes.Add(container);
        }

        foreach (var child in await BrowseChildrenAsync(container, cancellationToken))
        {
            var childNode = ExpandedNodeId.ToNodeId(child.NodeId, namespaceUris);
            // SDS-CMP-36 — A child of a container for the model change check
            containerNodes.Add(childNode);
            // SDS-CMP-37 — NodeVersion property of the container
            if (child.BrowseName == NodeVersion)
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

    // SDS-EMAP-123 — Nested container children of each present instance, named instance/child
    private async Task<List<string>> NestedAsync(List<ReferenceDescription> instances, NestedContainer nested, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        var paths = instances.ConvertAll(u => (ExpandedNodeId.ToNodeId(u.NodeId, namespaceUris), new[] { nested.Name }));
        var nestedContainers = await TranslateAsync(paths, cancellationToken);
        for (var i = 0; i < instances.Count; i++)
        {
            foreach (var child in await BrowseChildrenAsync(nestedContainers[i], cancellationToken))
            {
                if (await IsTypeOfAsync(child, nested.Type, cancellationToken))
                {
                    names.Add(instances[i].BrowseName.Name + "/" + child.BrowseName.Name);
                }
            }
        }

        return names;
    }

    // SDS-CMP-34 — Drop the instances whose IsPresent value is false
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

    // SDS-CMP-35 — Facets of the profile listed in ServerProfileArray
    private async Task<IReadOnlySet<string>> ReadFacetsAsync(CancellationToken cancellationToken)
    {
        var listed = new HashSet<string>(StringComparer.Ordinal);
        var values = await ReadValuesAsync([VariableIds.Server_ServerCapabilities_ServerProfileArray], cancellationToken);
        if (values[0] is not { } value || !StatusCode.IsGood(value.StatusCode) || !value.WrappedValue.TryGetValue(out ArrayOf<string> profiles))
        {
            return listed;
        }

        var span = profiles.Span;
        foreach (var facet in profile.Facets)
        {
            if (span.Contains(facet))
            {
                listed.Add(facet);
            }
        }

        return listed;
    }

    // SDS-CMP-29 — Subtype test over the node cache type tree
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
