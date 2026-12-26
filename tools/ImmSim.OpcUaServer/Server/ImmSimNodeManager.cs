using System.Globalization;
using System.Text.Json;
using ImmSim.OpcUaServer.Configuration;
using Opc.Ua;
using Opc.Ua.Export;
using Opc.Ua.Server;
using LocalizedText = Opc.Ua.LocalizedText;

namespace ImmSim.OpcUaServer.Server;

/// <summary>Loads the NodeSets, builds the machine from IMM_MES_InterfaceType, and sends its cycle parameter events.</summary>
internal sealed class ImmSimNodeManager : AsyncCustomNodeManager
{
    private const string DiNamespace = "http://opcfoundation.org/UA/DI/";
    private const string GeneralTypesNamespace = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/";
    private const string Imm2MesNamespace = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/";

    // Must equal the namespace URI in NodeSets/ImmSim.NodeSet2.xml
    private const string ImmSimNamespace = "urn:immsimulation:imm";

    private const uint DeviceSetId = 5001;
    private const uint ImmMesInterfaceTypeId = 1007;
    // The PLC messages name these two NodeIds
    private const uint ImmSimCycleParametersEventTypeId = 1100;
    private const uint MachineId = 1000;

    /// <summary>Namespaces of the loaded NodeSets, in dependency order.</summary>
    public static readonly string[] NamespacesInOrder = [DiNamespace, GeneralTypesNamespace, Imm2MesNamespace, ImmSimNamespace];

    // In dependency order
    private static readonly string[] NodeSetFiles =
    [
        "Opc.Ua.Di.NodeSet2.xml",
        "Opc.Ua.PlasticsRubber.GeneralTypes.NodeSet2.xml",
        "Opc.Ua.PlasticsRubber.IMM2MES.NodeSet2.xml",
        "ImmSim.NodeSet2.xml"
    ];

    // Nodes of the machine by their path below the machine object
    private readonly Dictionary<string, BaseInstanceState> _machineNodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NodeMapping> _mappings = NodeMappingConfig.Mappings.ToDictionary(m => m.BrowsePath, StringComparer.Ordinal);
    private BaseObjectState? _machine;

    public ImmSimNodeManager(IServerInternal server, ApplicationConfiguration configuration)
        : base(server, configuration, NamespacesInOrder)
    {
    }

    /// <inheritdoc/>
    public override async ValueTask CreateAddressSpaceAsync(IDictionary<NodeId, IList<IReference>> externalReferences,
        CancellationToken cancellationToken = default)
    {
        foreach (var file in NodeSetFiles)
        {
            using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "NodeSets", file));
            var nodeSet = UANodeSet.Read(stream) ?? throw new InvalidDataException($"{file} is not a NodeSet.");
            var nodes = new NodeStateCollection();
            nodeSet.Import(SystemContext, nodes);
            foreach (var node in nodes)
            {
                await AddPredefinedNodeAsync(node, cancellationToken);
            }
        }

        await AddReverseReferencesAsync(externalReferences, cancellationToken);
        await CreateMachineAsync(externalReferences, cancellationToken);
    }

    /// <summary>Sets the write handler of one mapped variable.</summary>
    public void SetWriteHandler(string browsePath, Func<object?, CancellationToken, Task<ServiceResult>> write)
        => Variable(browsePath).OnSimpleWriteValueAsync = async (_, _, value, cancellationToken)
            => new AttributeWriteResult(await write(value.AsBoxedObject(), cancellationToken));

    /// <summary>Sets the handler of one mapped method.</summary>
    public void SetMethodHandler(string browsePath, Func<object?[], CancellationToken, Task<ServiceResult>> call)
        => Method(browsePath).OnCallMethod2Async = async (_, _, _, inputs, _, cancellationToken)
            => await call([.. inputs.ToArray()!.Select(ToClr)], cancellationToken);

    /// <summary>Sets a handler in the server for one method. It gets the inputs by argument name.</summary>
    public void SetServerMethodHandler(string browsePath, Action<IReadOnlyDictionary<string, Variant>> call)
    {
        var method = Method(browsePath);
        string[] names = method.InputArguments is { } arguments ? [.. arguments.Value.ToArray()!.Select(argument => argument.Name!)] : [];
        method.OnCallMethod2Async = (_, _, _, inputs, _, _) =>
        {
            call(names.Zip(inputs.ToArray()!).ToDictionary(input => input.First, input => input.Second));
            return new ValueTask<ServiceResult>(ServiceResult.Good);
        };
    }

    /// <summary>Publishes a new value of one mapped variable, converted to its OPC UA data type.</summary>
    public void UpdateValue(string browsePath, object value)
    {
        var variable = Variable(browsePath);
        variable.Value = value is string[] strings ? Variant.From(strings) : ToVariant(value, BuiltInTypeOf(variable.DataType));
        variable.Timestamp = DateTime.UtcNow;
        variable.StatusCode = StatusCodes.Good;
        variable.ClearChangeMasks(SystemContext, false);
    }

    /// <summary>Publishes a new status of one mapped variable. The last value stays.</summary>
    public void UpdateStatus(string browsePath, StatusCode status)
    {
        var variable = Variable(browsePath);
        variable.Timestamp = DateTime.UtcNow;
        variable.StatusCode = status;
        variable.ClearChangeMasks(SystemContext, false);
    }

    /// <summary>Sends one ImmSimCycleParametersEventType event from the machine.</summary>
    /// <param name="root">JSON attribute of the PLC message: baseEventData, and customEventData with one {"value": …} per event property.</param>
    /// <exception cref="FormatException">The JSON names another type or source, misses a mandatory member, has an unknown property,
    /// or has a value of the wrong type.</exception>
    public void FireCycleParameterEvent(JsonElement root)
    {
        var baseData = Member(root, "baseEventData");
        var properties = Member(root, "customEventData");
        var typeId = new NodeId(ImmSimCycleParametersEventTypeId, Index(ImmSimNamespace));
        CheckNodeId(baseData, "eventType", typeId);
        CheckNodeId(baseData, "sourceNode", Machine.NodeId);

        var ev = new BaseEventState(null);
        ev.Initialize(SystemContext, Machine, (EventSeverity)Member(baseData, "severity", JsonValueKind.Number).GetUInt16(),
            new LocalizedText(Member(baseData, "message", JsonValueKind.String).GetString()));
        // Event filters check TypeDefinitionId, clients read EventType
        ev.TypeDefinitionId = typeId;
        ev.EventType!.Value = typeId;

        var unknown = properties.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        // The declarations supply the BrowseName with the namespace index of the type that defines the property.
        foreach (var (_, node) in DeclaredChildren(typeId))
        {
            var declaration = (PropertyState)node;
            var name = declaration.BrowseName.Name!;
            if (!properties.TryGetProperty(name, out var property))
            {
                if (declaration.ModellingRuleId == ObjectIds.ModellingRule_Mandatory)
                {
                    throw new FormatException($"The cycle event misses the mandatory property {name}.");
                }

                continue;
            }

            unknown.Remove(name);
            ev.AddChild(new PropertyState(ev)
            {
                SymbolicName = name,
                BrowseName = declaration.BrowseName,
                DisplayName = declaration.DisplayName,
                ReferenceTypeId = ReferenceTypeIds.HasProperty,
                TypeDefinitionId = VariableTypeIds.PropertyType,
                DataType = declaration.DataType,
                ValueRank = declaration.ValueRank,
                Value = ReadJson(Member(property, "value", null), declaration)
            });
        }

        if (unknown.Count > 0)
        {
            throw new FormatException($"ImmSimCycleParametersEventType has no property {string.Join(", ", unknown)}.");
        }

        Machine.ReportEvent(SystemContext, ev);
    }

    private BaseObjectState Machine => _machine ?? throw new InvalidOperationException("The address space has not been created.");

    private async Task CreateMachineAsync(IDictionary<NodeId, IList<IReference>> externalReferences, CancellationToken cancellationToken)
    {
        var immSim = Index(ImmSimNamespace);
        _machine = new BaseObjectState(null)
        {
            NodeId = new NodeId(MachineId, immSim),
            BrowseName = new QualifiedName(NodeMappingConfig.MachineName, immSim),
            DisplayName = new LocalizedText(NodeMappingConfig.MachineName),
            SymbolicName = NodeMappingConfig.MachineName,
            TypeDefinitionId = new NodeId(ImmMesInterfaceTypeId, Index(Imm2MesNamespace)),
            EventNotifier = EventNotifiers.SubscribeToEvents
        };
        AddChildren(_machine, "", _machine.TypeDefinitionId);

        foreach (var item in NodeMappingConfig.ContainerItems)
        {
            var child = new BaseObjectState(null)
            {
                BrowseName = new QualifiedName(item.Name, Index(GeneralTypesNamespace)),
                DisplayName = new LocalizedText(item.Name),
                ReferenceTypeId = ReferenceTypeIds.HasComponent,
                TypeDefinitionId = new NodeId(item.GeneralTypesId, Index(GeneralTypesNamespace))
            };
            var path = item.ContainerPath + "/" + item.Name;
            Attach(Node(item.ContainerPath), child, path);
            AddChildren(child, path, child.TypeDefinitionId);
        }

        // A path in the configuration that matches no node is an error
        foreach (var path in NodeMappingConfig.OptionalNodes.Concat(NodeMappingConfig.StaticValues.Keys).Concat(_mappings.Keys))
        {
            Node(path);
        }

        foreach (var mapping in NodeMappingConfig.Methods)
        {
            Method(mapping.BrowsePath);
        }

        Link(ObjectIds.ObjectsFolder, ReferenceTypeIds.Organizes, _machine, externalReferences);
        // OPC 40077 clients look for machines in the DeviceSet of OPC UA DI
        Link(new NodeId(DeviceSetId, Index(DiNamespace)), ReferenceTypeIds.HasComponent, _machine, externalReferences);
        Link(ObjectIds.Server, ReferenceTypeIds.HasNotifier, _machine, externalReferences);
        await AddPredefinedNodeAsync(_machine, cancellationToken);
        await AddRootNotifierAsync(_machine, cancellationToken);
    }

    private void Link(NodeId source, NodeId referenceType, NodeState target, IDictionary<NodeId, IList<IReference>> externalReferences)
    {
        target.AddReference(referenceType, true, source);
        if (PredefinedNodes.TryGetValue(source, out var node))
        {
            node.AddReference(referenceType, false, target.NodeId);
        }
        else
        {
            AddExternalReference(source, referenceType, false, target.NodeId, externalReferences);
        }
    }

    /// <summary>Creates the mandatory and the configured optional children that the declarations give.</summary>
    private void AddChildren(BaseInstanceState parent, string parentPath, params NodeId[] declarations)
    {
        var created = new HashSet<QualifiedName>();
        foreach (var (referenceType, declaration) in declarations.SelectMany(DeclaredChildren))
        {
            var name = declaration.BrowseName.Name!;
            var path = parentPath.Length == 0 ? name : parentPath + "/" + name;
            var wanted = declaration.ModellingRuleId == ObjectIds.ModellingRule_Mandatory || NodeMappingConfig.OptionalNodes.Contains(path);
            if (!wanted || !created.Add(declaration.BrowseName))
            {
                continue;
            }

            BaseInstanceState child = declaration switch
            {
                MethodState method => new MethodState(null)
                {
                    MethodDeclarationId = method.NodeId,
                    Executable = method.Executable,
                    UserExecutable = method.UserExecutable
                },
                BaseVariableState variable => CreateVariable(variable, parent, path),
                _ => new BaseObjectState(null)
            };
            child.BrowseName = declaration.BrowseName;
            child.DisplayName = declaration.DisplayName;
            child.Description = declaration.Description;
            child.ReferenceTypeId = referenceType;
            child.TypeDefinitionId = declaration.TypeDefinitionId;
            Attach(parent, child, path);
            // The declaration in the parent type comes first, because it can refine the child's own type
            AddChildren(child, path, declaration.NodeId, declaration.TypeDefinitionId);
        }
    }

    private BaseVariableState CreateVariable(BaseVariableState declaration, BaseInstanceState parent, string path)
    {
        BaseVariableState variable = (declaration, parent) switch
        {
            (_, MethodState) => PropertyState<ArrayOf<Argument>>.With<StructureBuilder<Argument>>(parent),
            (PropertyState, _) => new PropertyState(null),
            _ => new BaseDataVariableState(null)
        };
        variable.DataType = declaration.DataType;
        variable.ValueRank = declaration.ValueRank;
        variable.ArrayDimensions = declaration.ArrayDimensions;
        // Only variables bound to the PLC are writable, so that no write is accepted and lost
        variable.AccessLevel = variable.UserAccessLevel = _mappings.TryGetValue(path, out var mapping) && mapping.Writable
            ? AccessLevels.CurrentReadOrWrite
            : AccessLevels.CurrentRead;
        variable.Timestamp = DateTime.UtcNow;

        if (mapping is not null)
        {
            variable.StatusCode = StatusCodes.BadWaitingForInitialData;
            // Until a bridge sets the real handler, there is no PLC to write to
            variable.OnSimpleWriteValue = (ISystemContext _, NodeState _, ref Variant _) => StatusCodes.BadNoCommunication;
        }
        else if (NodeMappingConfig.StaticValues.TryGetValue(path, out var value))
        {
            variable.Value = value;
            variable.StatusCode = StatusCodes.Good;
        }
        else if (parent is MethodState)
        {
            // InputArguments and OutputArguments
            variable.Value = declaration.Value;
            variable.StatusCode = StatusCodes.Good;
        }
        else
        {
            variable.Value = Opc.Ua.TypeInfo.GetDefaultVariantValue(declaration.DataType, declaration.ValueRank, Server.TypeTree);
            variable.StatusCode = StatusCodes.UncertainInitialValue;
        }

        return variable;
    }

    private void Attach(BaseInstanceState parent, BaseInstanceState child, string path)
    {
        child.NodeId = new NodeId(NodeMappingConfig.MachineName + "/" + path, Index(ImmSimNamespace));
        child.SymbolicName = child.BrowseName.Name!;
        // The SDK checks the inputs of a call against these two properties, not against the child nodes
        if (parent is MethodState method && child is PropertyState<ArrayOf<Argument>> arguments)
        {
            if (child.SymbolicName == BrowseNames.InputArguments)
            {
                method.InputArguments = arguments;
            }
            else
            {
                method.OutputArguments = arguments;
            }
        }
        else
        {
            parent.AddChild(child);
        }

        _machineNodes.Add(path, child);
    }

    /// <summary>Lists the components and properties of a loaded node and, for a type, of its loaded supertypes.</summary>
    private IEnumerable<(NodeId ReferenceType, BaseInstanceState Node)> DeclaredChildren(NodeId declaration)
    {
        while (!declaration.IsNull && PredefinedNodes.TryGetValue(declaration, out var node))
        {
            var references = new List<IReference>();
            node.GetReferences(SystemContext, references);
            foreach (var reference in references)
            {
                if (!reference.IsInverse
                    && (reference.ReferenceTypeId == ReferenceTypeIds.HasComponent || reference.ReferenceTypeId == ReferenceTypeIds.HasProperty)
                    && PredefinedNodes.TryGetValue((NodeId)reference.TargetId, out var target) && target is BaseInstanceState child)
                {
                    yield return (reference.ReferenceTypeId, child);
                }
            }

            declaration = node is BaseTypeState type ? type.SuperTypeId : NodeId.Null;
        }
    }

    private static JsonElement Member(JsonElement parent, string name, JsonValueKind? kind = JsonValueKind.Object)
        => parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var member) && (kind is null || member.ValueKind == kind)
            ? member
            : throw new FormatException($"The cycle event has no valid {name}.");

    private void CheckNodeId(JsonElement baseData, string name, NodeId expected)
    {
        var text = Member(baseData, name, JsonValueKind.String).GetString()!;
        if (ExpandedNodeId.ToNodeId(ExpandedNodeId.Parse(text), Server.NamespaceUris) != expected)
        {
            throw new FormatException($"The cycle event has the {name} {text}, which is not {expected}.");
        }
    }

    private Variant ReadJson(JsonElement json, PropertyState declaration)
    {
        var type = BuiltInTypeOf(declaration.DataType);
        try
        {
            return (declaration.ValueRank, type) switch
            {
                (ValueRanks.Scalar, BuiltInType.Boolean) => json.GetBoolean(),
                (ValueRanks.Scalar, BuiltInType.Int32) => json.GetInt32(),
                (ValueRanks.Scalar, BuiltInType.UInt64) => json.GetUInt64(),
                (ValueRanks.Scalar, BuiltInType.Double) => json.GetDouble(),
                (ValueRanks.Scalar, BuiltInType.String) => ReadString(json),
                (ValueRanks.OneDimension, BuiltInType.Int32) => Variant.From(json.EnumerateArray().Select(item => item.GetInt32()).ToArray()),
                (ValueRanks.OneDimension, BuiltInType.String) => Variant.From(json.EnumerateArray().Select(ReadString).ToArray()),
                _ => throw new NotSupportedException($"Event properties of type {type} with value rank {declaration.ValueRank} are not supported.")
            };
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            throw new FormatException($"The cycle event property {declaration.BrowseName.Name} is not a valid {type}: {json.GetRawText()}", e);
        }
    }

    private static string ReadString(JsonElement json) => json.GetString() ?? throw new FormatException("null");

    private static object? ToClr(Variant value) => value.TryGetValue(out ArrayOf<string> strings) ? strings.ToArray() : value.AsBoxedObject();

    private static Variant ToVariant(object value, BuiltInType type) => type switch
    {
        BuiltInType.Boolean => Convert.ToBoolean(value, CultureInfo.InvariantCulture),
        BuiltInType.Int32 => Convert.ToInt32(value, CultureInfo.InvariantCulture),
        BuiltInType.UInt16 => Convert.ToUInt16(value, CultureInfo.InvariantCulture),
        BuiltInType.UInt32 => Convert.ToUInt32(value, CultureInfo.InvariantCulture),
        BuiltInType.UInt64 => Convert.ToUInt64(value, CultureInfo.InvariantCulture),
        BuiltInType.Double => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        BuiltInType.String => (string)value,
        BuiltInType.LocalizedText => new LocalizedText((string)value),
        _ => throw new NotSupportedException($"Mapped variables of type {type} are not supported.")
    };

    private BuiltInType BuiltInTypeOf(NodeId dataType)
    {
        var type = Opc.Ua.TypeInfo.GetBuiltInType(dataType, Server.TypeTree);
        return type == BuiltInType.Enumeration ? BuiltInType.Int32 : type;
    }

    private BaseInstanceState Node(string path) => _machineNodes.TryGetValue(path, out var node)
        ? node
        : throw new InvalidOperationException($"NodeMappingConfig names {path}, which the machine does not have.");

    private BaseVariableState Variable(string path) => Node(path) as BaseVariableState
        ?? throw new InvalidOperationException($"{path} is not a variable.");

    private MethodState Method(string path) => Node(path) as MethodState
        ?? throw new InvalidOperationException($"{path} is not a method.");

    private ushort Index(string namespaceUri) => (ushort)Server.NamespaceUris.GetIndex(namespaceUri);
}
