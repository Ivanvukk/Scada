using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa.Nodes;

/// <summary>
/// Reads nodes for the tags of a session: browse path resolution, value kinds, and analog items.
/// </summary>
// SDS-CMP-21 — NodeReader holds browse path and value kind reads
internal static class NodeReader
{
    /// <summary>
    /// Resolves a parsed browse path to the one node it leads to, starting at the named IMM interface under the DeviceSet.
    /// </summary>
    /// <param name="views">View services of the current session.</param>
    /// <param name="namespaceUris">Namespace table of the current session.</param>
    /// <param name="immName">IMM name of the address.</param>
    /// <param name="elements">Elements of the address. No element leads to the IMM interface itself.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The node id, or <see cref="NodeId.Null"/> when the path does not lead to exactly one node.</returns>
    // SDS-CMP-20 — Browse path resolved from the IMM interface
    internal static async Task<NodeId> ResolveBrowsePathAsync(IViewServiceSetClientMethods views, NamespaceTable namespaceUris, string immName,
        IReadOnlyList<(string? NamespaceUri, string Name)> elements, CancellationToken cancellationToken)
    {
        // SDS-CMP-112 — DeviceSet from DiIds, no CompanionProfile needed
        var deviceSet = ExpandedNodeId.ToNodeId(DiIds.DeviceSet, namespaceUris);
        if (deviceSet.IsNull)
        {
            return NodeId.Null;
        }

        // SDS-CMP-22 — The one DeviceSet child named like the IMM, namespace ignored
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

        if (imm is null)
        {
            return NodeId.Null;
        }

        // SDS-CMP-72 — No element: the Interface itself is the object
        if (elements.Count == 0)
        {
            return ExpandedNodeId.ToNodeId(imm.NodeId, namespaceUris);
        }

        if (TagAddressResolver.BuildRelativePath(elements, namespaceUris, imm.BrowseName.NamespaceIndex) is not { } relativePath)
        {
            return NodeId.Null;
        }

        // SDS-CMP-20 — Translate from the IMM interface
        var path = new BrowsePath { StartingNode = ExpandedNodeId.ToNodeId(imm.NodeId, namespaceUris), RelativePath = relativePath };
        var translateResponse = await views.TranslateBrowsePathsToNodeIdsAsync(null!, new[] { path }, cancellationToken);
        var result = translateResponse.Results[0];
        // SDS-CMP-26 — Bad result or not exactly one target
        if (StatusCode.IsBad(result.StatusCode) || result.Targets.Count != 1)
        {
            return NodeId.Null;
        }

        return ExpandedNodeId.ToNodeId(result.Targets[0].TargetId, namespaceUris);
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
    // SDS-CMP-56 — VariableType browsed once for the value kind and analog item
    internal static async Task<(ValueKind? Kind, AnalogItem? AnalogItem)> ReadValueKindAsync(IViewServiceSetClientMethods views,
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
        // SDS-CMP-55 — EngineeringUnits and EURange of a BaseAnalogType variable or subtype
        var analogItem = !variableType.IsNull && await typeTree.IsTypeOfAsync(variableType, VariableTypeIds.BaseAnalogType, cancellationToken)
            ? await ReadAnalogItemAsync(views, attributes, namespaceUris, tagId, nodeId, cancellationToken)
            : null;
        return (kind, analogItem);
    }

    // SDS-CMP-56 — Converter chosen from VariableType, then DataType
    private static async Task<ValueKind?> ChooseValueKindAsync(IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes,
        NamespaceTable namespaceUris, NodeId nodeId, NodeId variableType, CancellationToken cancellationToken)
    {
        // SDS-CMP-47 — OptionSetValues property of an OptionSetType variable
        if (variableType == VariableTypeIds.OptionSetType)
        {
            var optionSetValues = await ReadPropertyAsync(views, attributes, namespaceUris, nodeId, BrowseNames.OptionSetValues, cancellationToken);
            // SDS-CMP-48 — Missing or Bad property keeps the kind without names
            return new ValueKind(ValueKindType.OptionSet, optionSetValues.TryGetValue(out ArrayOf<LocalizedText> texts) ? OptionSetConverter.Names(texts) : NoNames);
        }

        // SDS-CMP-50 — EnumValues property of a MultiStateValueDiscreteType variable
        if (variableType == VariableTypeIds.MultiStateValueDiscreteType)
        {
            var enumValues = await ReadPropertyAsync(views, attributes, namespaceUris, nodeId, BrowseNames.EnumValues, cancellationToken);
            // SDS-CMP-51 — Missing or Bad property keeps the kind without names
            return new ValueKind(ValueKindType.MultiState, enumValues.TryGetStructure(out ArrayOf<EnumValueType> entries) ? MultiStateConverter.Names(entries) : NoNames);
        }

        var dataType = await ReadAttributeAsync(attributes, nodeId, Attributes.DataType, cancellationToken);
        if (!dataType.TryGetValue(out NodeId dataTypeId))
        {
            return null;
        }

        // SDS-CMP-52 — Duration data type
        if (dataTypeId == DataTypeIds.Duration)
        {
            return new ValueKind(ValueKindType.Duration, NoNames);
        }

        // SDS-CMP-53 — Image data type or one of its standard subtypes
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

        // SDS-CMP-54 — OptionSet data type with the names of its definition
        if (enumDefinition.IsOptionSet)
        {
            return new ValueKind(ValueKindType.OptionSet, OptionSetConverter.Names(enumDefinition));
        }

        // SDS-CMP-45 — EnumDefinition of an Enumeration data type
        return new ValueKind(ValueKindType.Enumeration, EnumerationConverter.Names(enumDefinition));
    }

    // SDS-CMP-55 — Both properties in one translate and one read
    private static async Task<AnalogItem> ReadAnalogItemAsync(IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes,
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

        // SDS-CMP-55 — null where the server does not provide a property
        var engineeringUnits = values[0].AsBoxedObject() is ExtensionObject euExtension && euExtension.TryGetValue(out EUInformation? eu) && eu is not null
            ? (eu.DisplayName.Text ?? string.Empty, eu.UnitId)
            : ((string, int)?)null;
        var euRange = values[1].AsBoxedObject() is ExtensionObject rangeExtension && rangeExtension.TryGetValue(out Opc.Ua.Range? range) && range is not null
            ? (range.Low, range.High)
            : ((double, double)?)null;
        // SDS-OPC-375 — Internal record, not the wire type
        return new AnalogItem(tagId, engineeringUnits, euRange);
    }

    // SDS-CMP-55, SDS-CMP-47, SDS-CMP-50 — Relative path to a property by its standard BrowseName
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

    /// <summary>
    /// Reads the value of a property of a node by its standard BrowseName.
    /// </summary>
    /// <returns>The value, or <see cref="Variant.Null"/> when the property is missing or Bad.</returns>
    // SDS-CMP-47, SDS-CMP-50, SDS-CMP-74 — Property of a node by its standard BrowseName
    internal static async Task<Variant> ReadPropertyAsync(IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes,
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

    // SDS-CMP-56 — One attribute, null unless Good
    private static async Task<Variant> ReadAttributeAsync(IAttributeServiceSetClientMethods attributes, NodeId nodeId, uint attributeId,
        CancellationToken cancellationToken)
    {
        var read = new ReadValueId { NodeId = nodeId, AttributeId = attributeId };
        var response = await attributes.ReadAsync(null!, 0, TimestampsToReturn.Neither, new[] { read }, cancellationToken);
        var result = response.Results[0];
        return StatusCode.IsGood(result.StatusCode) ? result.WrappedValue : Variant.Null;
    }
}
