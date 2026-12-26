using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Diagnostics;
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
/// <param name="typeTable">Type tree of the session, for the built-in type of a data type.</param>
/// <param name="namespaceUris">Namespace table of the session.</param>
/// <param name="logger">Logger for variables left out of the Variable list.</param>
/// <param name="deviceName">Name of the served device.</param>
internal sealed class InterfaceDiscovery(
    CompanionProfile profile,
    IViewServiceSetClientMethods views,
    IAttributeServiceSetClientMethods attributes,
    IAsyncTypeTable typeTree,
    ITypeTable typeTable,
    NamespaceTable namespaceUris,
    ILogger logger,
    string deviceName)
{
    // SDS-CMP-169 — Deepest object nesting below an Interface
    private const int MaxDepth = 10;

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

        var name = reference.BrowseName.Name ?? string.Empty;
        // SDS-CMP-160 — Components: the Interface, its instances, their nested instances
        var components = new List<(string Name, NodeId Node, (string NamespaceUri, string Name)[] Elements)> { (name, interfaceNode, []) };
        for (var i = 0; i < containers.Count; i++)
        {
            var container = ProfileElement(containers[i].Name);
            foreach (var instance in instances[i])
            {
                components.Add((instance.BrowseName.Name ?? string.Empty, ToNodeId(instance), [container, Element(instance)]));
            }

            if (containers[i].Nested is { } nested)
            {
                var nestedInstances = await NestedAsync(instances[i], nested, cancellationToken);
                nestedPlaceholders[containers[i].Name.Name] = nestedInstances.ConvertAll(n => n.Name);
                foreach (var (nestedName, instance, child) in nestedInstances)
                {
                    components.Add((nestedName, ToNodeId(child), [container, Element(instance), ProfileElement(nested.Name), Element(child)]));
                }
            }
        }

        var variables = new List<VariableInfo>();
        var skipped = ContainerNames();
        foreach (var component in components)
        {
            await ListVariablesAsync(name, component, skipped, variables, cancellationToken);
        }

        return new InterfaceInfo(interfaceNode, name, identification, placeholders, nestedPlaceholders)
        {
            ContainerNodes = containerNodes,
            NodeVersions = nodeVersions,
            Variables = variables
        };
    }

    private NodeId ToNodeId(ReferenceDescription reference) => ExpandedNodeId.ToNodeId(reference.NodeId, namespaceUris);

    // SDS-CMP-161 — Element of a browsed node with its namespace URI
    private (string NamespaceUri, string Name) Element(ReferenceDescription reference)
        => (namespaceUris.GetString(reference.BrowseName.NamespaceIndex) ?? string.Empty, reference.BrowseName.Name ?? string.Empty);

    // SDS-CMP-161 — Profile name with its namespace URI, namespace 0 when none
    private (string NamespaceUri, string Name) ProfileElement((string? NamespaceUri, string Name) name)
        => (name.NamespaceUri ?? Namespaces.OpcUa, name.Name);

    // SDS-CMP-165 — BrowseNames of the profile Containers, skipped when listing variables
    private HashSet<QualifiedName> ContainerNames()
    {
        var names = new HashSet<QualifiedName>();
        foreach (var container in profile.Containers)
        {
            AddName(names, container.Name);
            if (container.Nested is { } nested)
            {
                AddName(names, nested.Name);
            }
        }

        return names;
    }

    private void AddName(HashSet<QualifiedName> names, (string? NamespaceUri, string Name) name)
    {
        var index = name.NamespaceUri is null ? 0 : namespaceUris.GetIndex(name.NamespaceUri);
        if (index >= 0)
        {
            names.Add(new QualifiedName(name.Name, (ushort)index));
        }
    }

    /// <summary>
    /// Lists the variables of the Variable list below one component, with their data types.
    /// </summary>
    // SDS-CMP-158 — Read DataType and ValueRank of each listed variable
    private async Task ListVariablesAsync(string interfaceName, (string Name, NodeId Node, (string NamespaceUri, string Name)[] Elements) component,
        HashSet<QualifiedName> skipped, List<VariableInfo> variables, CancellationToken cancellationToken)
    {
        var found = new List<(NodeId Node, string Name, (string NamespaceUri, string Name)[] Elements)>();
        await CollectVariablesAsync(interfaceName, component.Node, component.Elements.Length, string.Empty, component.Elements, skipped, found,
            cancellationToken);
        if (found.Count == 0)
        {
            return;
        }

        var reads = new ReadValueId[found.Count * 2];
        for (var i = 0; i < found.Count; i++)
        {
            reads[2 * i] = new ReadValueId { NodeId = found[i].Node, AttributeId = Attributes.DataType };
            reads[(2 * i) + 1] = new ReadValueId { NodeId = found[i].Node, AttributeId = Attributes.ValueRank };
        }

        var response = await attributes.ReadAsync(null!, 0, TimestampsToReturn.Neither, reads, cancellationToken);
        for (var i = 0; i < found.Count; i++)
        {
            var dataType = response.Results[2 * i];
            var valueRank = response.Results[(2 * i) + 1];
            // A variable whose DataType or ValueRank cannot be read is left out.
            if (!StatusCode.IsGood(dataType.StatusCode) || !dataType.WrappedValue.TryGetValue(out NodeId dataTypeId)
                || !StatusCode.IsGood(valueRank.StatusCode) || !valueRank.WrappedValue.TryGetValue(out int rank))
            {
                // SDS-CMP-170 — Bad DataType or ValueRank read logged
                if (StatusCode.IsBad(dataType.StatusCode) || StatusCode.IsBad(valueRank.StatusCode))
                {
                    OpcUaLog.VariableDataTypeUnreadable(logger, deviceName, component.Name + "/" + found[i].Name);
                }

                continue;
            }

            variables.Add(new VariableInfo(component.Name, found[i].Name, TagAddressResolver.BuildAddress(interfaceName, found[i].Elements),
                await DataTypeNameAsync(dataTypeId, rank, cancellationToken)));
        }
    }

    // SDS-CMP-165, SDS-CMP-257 — Walk HasComponent and HasProperty below a node
    private async Task CollectVariablesAsync(string interfaceName, NodeId node, int depth, string path, (string NamespaceUri, string Name)[] elements,
        HashSet<QualifiedName> skipped, List<(NodeId Node, string Name, (string NamespaceUri, string Name)[] Elements)> found,
        CancellationToken cancellationToken)
    {
        // SDS-CMP-169 — Nesting deeper than 10 fails the discovery
        if (depth > MaxDepth)
        {
            throw new InvalidOperationException($"The objects below Interface {interfaceName} nest deeper than {MaxDepth} levels.");
        }

        foreach (var child in await BrowseAsync(node, ReferenceTypeIds.HasComponent, cancellationToken))
        {
            if (!TryListedChild(child, path, elements, skipped, out var childPath, out var childElements))
            {
                continue;
            }

            if (child.NodeClass == NodeClass.Object)
            {
                await CollectVariablesAsync(interfaceName, ToNodeId(child), depth + 1, childPath, childElements, skipped, found, cancellationToken);
            }
            else if (child.NodeClass == NodeClass.Variable)
            {
                found.Add((ToNodeId(child), childPath, childElements));
            }
        }

        // SDS-CMP-257, SDS-CMP-258 — Properties listed as variables, never descended into
        foreach (var property in await BrowseAsync(node, ReferenceTypeIds.HasProperty, cancellationToken))
        {
            if (property.NodeClass == NodeClass.Variable && TryListedChild(property, path, elements, skipped, out var propertyPath, out var propertyElements))
            {
                found.Add((ToNodeId(property), propertyPath, propertyElements));
            }
        }
    }

    // SDS-CMP-157, SDS-CMP-166 — Namespace check, browse path, and address elements of a child
    private bool TryListedChild(ReferenceDescription child, string path, (string NamespaceUri, string Name)[] elements, HashSet<QualifiedName> skipped,
        out string childPath, out (string NamespaceUri, string Name)[] childElements)
    {
        var namespaceUri = namespaceUris.GetString(child.BrowseName.NamespaceIndex);
        if (namespaceUri is null || !(profile.VariableNamespaces.Contains(namespaceUri) || IsMessageField(child.BrowseName)) || skipped.Contains(child.BrowseName))
        {
            childPath = string.Empty;
            childElements = [];
            return false;
        }

        var childName = child.BrowseName.Name ?? string.Empty;
        childPath = path.Length == 0 ? childName : path + "/" + childName;
        childElements = [.. elements, (namespaceUri, childName)];
        return true;
    }

    // SDS-CMP-261 — Message and Severity of the OPC UA base namespace
    private static bool IsMessageField(QualifiedName name) => name.NamespaceIndex == 0 && name.Name is BrowseNames.Message or BrowseNames.Severity;

    // SDS-CMP-163, SDS-CMP-168 — Array, Enumeration, Structure, or the built-in type name
    private async ValueTask<string> DataTypeNameAsync(NodeId dataType, int valueRank, CancellationToken cancellationToken)
    {
        if (valueRank != ValueRanks.Scalar)
        {
            return "Array";
        }

        if (await typeTree.IsTypeOfAsync(dataType, DataTypeIds.Enumeration, cancellationToken))
        {
            return "Enumeration";
        }

        if (await typeTree.IsTypeOfAsync(dataType, DataTypeIds.Structure, cancellationToken))
        {
            return "Structure";
        }

        return (await TypeInfo.GetBuiltInTypeAsync(dataType, typeTable, cancellationToken)).ToString();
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
    private async Task<List<(string Name, ReferenceDescription Instance, ReferenceDescription Child)>> NestedAsync(List<ReferenceDescription> instances,
        NestedContainer nested, CancellationToken cancellationToken)
    {
        var names = new List<(string Name, ReferenceDescription Instance, ReferenceDescription Child)>();
        var paths = instances.ConvertAll(u => (ExpandedNodeId.ToNodeId(u.NodeId, namespaceUris), new[] { nested.Name }));
        var nestedContainers = await TranslateAsync(paths, cancellationToken);
        for (var i = 0; i < instances.Count; i++)
        {
            foreach (var child in await BrowseChildrenAsync(nestedContainers[i], cancellationToken))
            {
                if (await IsTypeOfAsync(child, nested.Type, cancellationToken))
                {
                    names.Add((instances[i].BrowseName.Name + "/" + child.BrowseName.Name, instances[i], child));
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
        // SDS-CMP-253 — Bad or invalid ServerProfileArray fails the discovery
        if (values[0] is not { } value || !StatusCode.IsGood(value.StatusCode) || !value.WrappedValue.TryGetValue(out ArrayOf<string> profiles))
        {
            throw new InvalidOperationException($"ServerProfileArray of device {deviceName} is Bad or not a list of strings.");
        }

        var span = profiles.Span;
        foreach (var facet in profile.Facets)
        {
            if (span.Contains(facet.Uri))
            {
                listed.Add(facet.Uri);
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

    private Task<List<ReferenceDescription>> BrowseChildrenAsync(NodeId node, CancellationToken cancellationToken)
        => BrowseAsync(node, ReferenceTypeIds.HierarchicalReferences, cancellationToken);

    private async Task<List<ReferenceDescription>> BrowseAsync(NodeId node, NodeId referenceTypeId, CancellationToken cancellationToken)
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
            ReferenceTypeId = referenceTypeId,
            IncludeSubtypes = true,
            ResultMask = (uint)(BrowseResultMask.BrowseName | BrowseResultMask.NodeClass | BrowseResultMask.TypeDefinition)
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
