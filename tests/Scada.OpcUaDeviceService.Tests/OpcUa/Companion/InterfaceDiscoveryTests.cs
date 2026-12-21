using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Companion;

/// <summary>
/// Discovery over an address space model of one EUROMAP 77 server. The companion namespaces sit behind another namespace,
/// so a fixed namespace index would miss them.
/// </summary>
public sealed class InterfaceDiscoveryTests
{
    private const string MachineNamespace = "urn:test:machine";

    private readonly NamespaceTable _namespaces = new();
    private readonly TypeTable _types;
    private readonly FakeViewServices _views = new();
    private readonly FakeAttributeServices _attributes = new();
    private readonly ushort _machine;
    private readonly NodeId _deviceSet;
    private readonly NodeId _immType;
    private readonly NodeId _mouldType;
    private readonly NodeId _injectionUnitType;
    private readonly NodeId _powerUnitType;
    private readonly NodeId _temperatureZoneType;

    public InterfaceDiscoveryTests()
    {
        _namespaces.GetIndexOrAppend("urn:test:other");
        _namespaces.GetIndexOrAppend(DiIds.DiNamespace);
        _namespaces.GetIndexOrAppend(EuromapIds.GeneralTypesNamespace);
        _namespaces.GetIndexOrAppend(EuromapIds.Imm2MesNamespace);
        _machine = (ushort)_namespaces.GetIndexOrAppend(MachineNamespace);
        _types = new TypeTable(_namespaces);
        _deviceSet = ExpandedNodeId.ToNodeId(DiIds.DeviceSet, _namespaces);
        _immType = ExpandedNodeId.ToNodeId(EuromapIds.ImmMesInterfaceType, _namespaces);
        _mouldType = ExpandedNodeId.ToNodeId(EuromapIds.MouldType, _namespaces);
        _injectionUnitType = ExpandedNodeId.ToNodeId(EuromapIds.InjectionUnitType, _namespaces);
        _powerUnitType = ExpandedNodeId.ToNodeId(EuromapIds.PowerUnitType, _namespaces);
        _temperatureZoneType = ExpandedNodeId.ToNodeId(EuromapIds.TemperatureZoneType, _namespaces);
        _types.AddSubtype(ObjectTypeIds.BaseObjectType, NodeId.Null);
        foreach (var type in new[] { _immType, _mouldType, _injectionUnitType, _powerUnitType, _temperatureZoneType })
        {
            _types.AddSubtype(type, ObjectTypeIds.BaseObjectType);
        }
    }

    private InterfaceDiscovery Discovery() => new(Euromap77Profile.Instance, _views, _attributes, new FakeAsyncTypeTable(_types), _namespaces);

    private NodeId Node(string name) => new(name, _machine);

    private QualifiedName Name((string? NamespaceUri, string Name) browseName)
        => new(browseName.Name, (ushort)_namespaces.GetIndex(browseName.NamespaceUri!));

    private NodeId Add(NodeId parent, string id, QualifiedName browseName, NodeId typeDefinition)
    {
        var node = Node(id);
        if (!_views.ChildrenOf.TryGetValue(parent, out var children))
        {
            _views.ChildrenOf[parent] = children = [];
        }

        children.Add(new ReferenceDescription { NodeId = node, BrowseName = browseName, TypeDefinition = typeDefinition });
        _views.ChildrenOf.TryAdd(node, []);
        return node;
    }

    private void Value(NodeId node, Variant value) => _attributes.Values[node] = new DataValue(value);

    private void ServerProfiles(params string[] profiles)
        => Value(VariableIds.Server_ServerCapabilities_ServerProfileArray, Variant.From((ArrayOf<string>)profiles));

    /// <summary>One IMM interface of a machine-specific subtype with MachineInformation and all three containers.</summary>
    private NodeId AddImm(string name)
    {
        var machineImmType = Node(name + "Type");
        _types.AddSubtype(machineImmType, _immType);
        var imm = Add(_deviceSet, name, new QualifiedName(name, _machine), machineImmType);
        var information = Add(imm, name + ".MachineInformation", Name(EuromapIds.MachineInformation), ObjectTypeIds.BaseObjectType);
        Value(Add(information, name + ".Manufacturer", Name((DiIds.DiNamespace, "Manufacturer")), VariableTypeIds.PropertyType),
            Variant.From(new LocalizedText("en", "Acme")));
        Value(Add(information, name + ".Model", Name((DiIds.DiNamespace, "Model")), VariableTypeIds.PropertyType),
            Variant.From(new LocalizedText("en", "X200")));
        Value(Add(information, name + ".SerialNumber", Name((DiIds.DiNamespace, "SerialNumber")), VariableTypeIds.PropertyType),
            Variant.From("12345"));
        Value(Add(information, name + ".RevisionCounter", Name((DiIds.DiNamespace, "RevisionCounter")), VariableTypeIds.PropertyType),
            Variant.From(3));
        return imm;
    }

    private NodeId Container(NodeId imm, (string? NamespaceUri, string Name) browseName)
        => Add(imm, imm.IdentifierAsString + "." + browseName.Name, Name(browseName), ObjectTypeIds.BaseObjectType);

    private NodeId Placeholder(NodeId container, string name, NodeId type, (string? NamespaceUri, string Name) isPresentName, bool? isPresent)
    {
        var instance = Add(container, container.IdentifierAsString + "." + name, new QualifiedName(name, _machine), type);
        if (isPresent is { } present)
        {
            Value(Add(instance, instance.IdentifierAsString + ".IsPresent", Name(isPresentName), VariableTypeIds.PropertyType), Variant.From(present));
        }

        return instance;
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.1")]
    [Trait("Requirement", "FDS-CMP-03.2")]
    [Trait("Requirement", "SDS-CMP-28")]
    [Trait("Requirement", "SDS-CMP-29")]
    public async Task Every_DeviceSet_child_of_a_subtype_of_IMM_MES_InterfaceType_is_found_and_no_other_child()
    {
        AddImm("IMM_Acme_12345");
        AddImm("IMM_Acme_67890");
        Add(_deviceSet, "Gateway", new QualifiedName("Gateway", _machine), ObjectTypeIds.BaseObjectType);
        Add(_deviceSet, "NoType", new QualifiedName("NoType", _machine), NodeId.Null);

        var result = await Discovery().DiscoverAsync(CancellationToken.None);

        Assert.Equal(["IMM_Acme_12345", "IMM_Acme_67890"], result.Interfaces.Select(i => i.Name));
        Assert.Equal(Node("IMM_Acme_12345"), result.Interfaces[0].NodeId);
        Assert.Equal(_deviceSet, _views.Browsed[0].NodeId);
        Assert.Equal(ReferenceTypeIds.HierarchicalReferences, _views.Browsed[0].ReferenceTypeId);
        Assert.True(_views.Browsed[0].IncludeSubtypes);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-11.1")]
    [Trait("Requirement", "SDS-CMP-03")]
    public async Task Discovery_uses_only_the_names_of_the_profile_it_is_built_with()
    {
        var otherType = Node("OtherInterfaceType");
        _types.AddSubtype(otherType, ObjectTypeIds.BaseObjectType);
        var other = Add(_deviceSet, "Other_1", new QualifiedName("Other_1", _machine), otherType);
        var identification = Add(other, "Other_1.Identification", new QualifiedName("Identification", _machine), ObjectTypeIds.BaseObjectType);
        Value(Add(identification, "Other_1.Vendor", new QualifiedName("Vendor", _machine), VariableTypeIds.PropertyType), Variant.From("Acme"));
        AddImm("IMM_Acme_12345");
        var profile = new CompanionProfile(DiIds.DeviceSet, new ExpandedNodeId(otherType, MachineNamespace), (MachineNamespace, "Identification"),
            [(MachineNamespace, "Vendor")], [], [], []);

        var result = await new InterfaceDiscovery(profile, _views, _attributes, new FakeAsyncTypeTable(_types), _namespaces).DiscoverAsync(CancellationToken.None);

        var found = Assert.Single(result.Interfaces);
        Assert.Equal("Other_1", found.Name);
        Assert.Equal("Acme", Assert.Single(found.Identification).Value);
        Assert.Empty(found.Placeholders);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.2")]
    [Trait("Requirement", "SDS-CMP-29")]
    public async Task An_instance_of_IMM_MES_InterfaceType_itself_is_an_IMM_interface()
    {
        Add(_deviceSet, "IMM_Plain_1", new QualifiedName("IMM_Plain_1", _machine), _immType);

        var result = await Discovery().DiscoverAsync(CancellationToken.None);

        Assert.Equal("IMM_Plain_1", Assert.Single(result.Interfaces).Name);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.1")]
    [Trait("Requirement", "SDS-CMP-28")]
    public async Task Server_without_the_DI_namespace_has_no_IMM_interface_and_is_not_browsed()
    {
        var discovery = new InterfaceDiscovery(Euromap77Profile.Instance, _views, _attributes, new FakeAsyncTypeTable(_types), new NamespaceTable());

        var result = await discovery.DiscoverAsync(CancellationToken.None);

        Assert.Empty(result.Interfaces);
        Assert.Empty(_views.Browsed);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.3")]
    [Trait("Requirement", "SDS-CMP-30")]
    [Trait("Requirement", "SDS-CMP-31")]
    [Trait("Requirement", "SDS-CMP-32")]
    public async Task MachineInformation_holds_each_property_the_server_provides_by_BrowseName()
    {
        AddImm("IMM_Acme_12345");

        var result = await Discovery().DiscoverAsync(CancellationToken.None);

        var information = Assert.Single(result.Interfaces).Identification;
        Assert.Equal(4, information.Count);
        Assert.Equal("Acme", information["Manufacturer"]);
        Assert.Equal("X200", information["Model"]);
        Assert.Equal("12345", information["SerialNumber"]);
        Assert.Equal(3L, information["RevisionCounter"]);
        // The properties are found over translated browse paths from the IMM interface, not by browsing MachineInformation.
        Assert.Contains(_views.Translated, p => p.StartingNode == Node("IMM_Acme_12345") && p.RelativePath.Elements.Count == 2);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.3")]
    [Trait("Requirement", "SDS-CMP-31")]
    public async Task A_property_read_with_bad_status_is_left_out()
    {
        AddImm("IMM_Acme_12345");
        _attributes.Values[Node("IMM_Acme_12345.Model")] = DataValue.FromStatusCode(StatusCodes.BadNotReadable);

        var result = await Discovery().DiscoverAsync(CancellationToken.None);

        Assert.DoesNotContain("Model", Assert.Single(result.Interfaces).Identification.Keys);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.10")]
    [Trait("Requirement", "SDS-CMP-33")]
    public async Task Moulds_injection_units_and_power_units_are_the_container_children_of_their_placeholder_types()
    {
        var imm = AddImm("IMM_Acme_12345");
        var moulds = Container(imm, EuromapIds.Moulds);
        Placeholder(moulds, "Mould_1", _mouldType, EuromapIds.MouldIsPresent, true);
        Add(moulds, "Moulds.NodeVersion", new QualifiedName("NodeVersion"), VariableTypeIds.PropertyType);
        var injectionUnits = Container(imm, EuromapIds.InjectionUnits);
        var machineInjectionUnitType = Node("AcmeInjectionUnitType");
        _types.AddSubtype(machineInjectionUnitType, _injectionUnitType);
        Placeholder(injectionUnits, "InjectionUnit_1", machineInjectionUnitType, EuromapIds.InjectionUnitIsPresent, true);
        Placeholder(injectionUnits, "InjectionUnit_2", _injectionUnitType, EuromapIds.InjectionUnitIsPresent, true);
        var powerUnits = Container(imm, EuromapIds.PowerUnits);
        Placeholder(powerUnits, "PowerUnit_1", _powerUnitType, EuromapIds.MouldIsPresent, null);
        Placeholder(powerUnits, "NotAPowerUnit", ObjectTypeIds.BaseObjectType, EuromapIds.MouldIsPresent, null);

        var found = Assert.Single((await Discovery().DiscoverAsync(CancellationToken.None)).Interfaces);

        Assert.Equal(["Mould_1"], found.Placeholders[EuromapIds.Moulds.Name]);
        Assert.Equal(["InjectionUnit_1", "InjectionUnit_2"], found.Placeholders[EuromapIds.InjectionUnits.Name]);
        Assert.Equal(["PowerUnit_1"], found.Placeholders[EuromapIds.PowerUnits.Name]);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.10")]
    [Trait("Requirement", "SDS-CMP-33")]
    public async Task IMM_interface_without_containers_has_empty_placeholder_lists()
    {
        AddImm("IMM_Acme_12345");

        var found = Assert.Single((await Discovery().DiscoverAsync(CancellationToken.None)).Interfaces);

        Assert.Empty(found.Placeholders[EuromapIds.Moulds.Name]);
        Assert.Empty(found.Placeholders[EuromapIds.InjectionUnits.Name]);
        Assert.Empty(found.Placeholders[EuromapIds.PowerUnits.Name]);
        Assert.All(found.NestedPlaceholders.Values, Assert.Empty);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.10")]
    [Trait("Requirement", "FDS-CMP-03.4")]
    [Trait("Requirement", "SDS-CMP-34")]
    public async Task Mould_or_injection_unit_whose_IsPresent_is_false_is_dropped()
    {
        var imm = AddImm("IMM_Acme_12345");
        var moulds = Container(imm, EuromapIds.Moulds);
        Placeholder(moulds, "Mould_1", _mouldType, EuromapIds.MouldIsPresent, false);
        Placeholder(moulds, "Mould_2", _mouldType, EuromapIds.MouldIsPresent, true);
        var injectionUnits = Container(imm, EuromapIds.InjectionUnits);
        Placeholder(injectionUnits, "InjectionUnit_1", _injectionUnitType, EuromapIds.InjectionUnitIsPresent, true);
        Placeholder(injectionUnits, "InjectionUnit_2", _injectionUnitType, EuromapIds.InjectionUnitIsPresent, false);
        // No IsPresent value is not a false value.
        Placeholder(injectionUnits, "InjectionUnit_3", _injectionUnitType, EuromapIds.InjectionUnitIsPresent, null);

        var found = Assert.Single((await Discovery().DiscoverAsync(CancellationToken.None)).Interfaces);

        Assert.Equal(["Mould_2"], found.Placeholders[EuromapIds.Moulds.Name]);
        Assert.Equal(["InjectionUnit_1", "InjectionUnit_3"], found.Placeholders[EuromapIds.InjectionUnits.Name]);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.4")]
    [Trait("Requirement", "SDS-CMP-34")]
    public async Task IsPresent_of_a_mould_is_read_in_the_general_types_namespace_and_of_an_injection_unit_in_IMM2MES()
    {
        var imm = AddImm("IMM_Acme_12345");
        // Each IsPresent sits in the namespace of the other type, so neither path matches and nothing is dropped.
        Placeholder(Container(imm, EuromapIds.Moulds), "Mould_1", _mouldType, EuromapIds.InjectionUnitIsPresent, false);
        Placeholder(Container(imm, EuromapIds.InjectionUnits), "InjectionUnit_1", _injectionUnitType, EuromapIds.MouldIsPresent, false);

        var found = Assert.Single((await Discovery().DiscoverAsync(CancellationToken.None)).Interfaces);

        Assert.Equal(["Mould_1"], found.Placeholders[EuromapIds.Moulds.Name]);
        Assert.Equal(["InjectionUnit_1"], found.Placeholders[EuromapIds.InjectionUnits.Name]);
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-03.5")]
    [Trait("Requirement", "SDS-CMP-35")]
    [InlineData(new[] { EuromapIds.BasicFacet }, true, false, false)]
    [InlineData(new[] { EuromapIds.BasicFacet, EuromapIds.JobsFacet }, true, true, false)]
    [InlineData(new[] { "http://opcfoundation.org/UA-Profile/Server/StandardUA2017", EuromapIds.ProductionDatasetManagementFacet }, false, false, true)]
    [InlineData(new string[0], false, false, false)]
    public async Task Facets_are_set_from_the_profile_strings_in_ServerProfileArray(string[] profiles, bool basic, bool jobs, bool datasets)
    {
        ServerProfiles(profiles);

        var result = await Discovery().DiscoverAsync(CancellationToken.None);

        Assert.Equal(basic, result.Facets.Contains(EuromapIds.BasicFacet));
        Assert.Equal(jobs, result.Facets.Contains(EuromapIds.JobsFacet));
        Assert.Equal(datasets, result.Facets.Contains(EuromapIds.ProductionDatasetManagementFacet));
        Assert.Contains(_attributes.Reads, r => r.NodeId == VariableIds.Server_ServerCapabilities_ServerProfileArray && r.AttributeId == Attributes.Value);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.5")]
    [Trait("Requirement", "SDS-CMP-35")]
    public async Task Unreadable_ServerProfileArray_sets_no_facet()
    {
        var result = await Discovery().DiscoverAsync(CancellationToken.None);

        Assert.Empty(result.Facets);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.3")]
    [Trait("Requirement", "SDS-CMP-30")]
    public async Task All_16_MachineInformation_properties_are_translated_from_the_IMM_interface()
    {
        var imm = AddImm("IMM_Acme_12345");

        await Discovery().DiscoverAsync(CancellationToken.None);

        var paths = _views.Translated.Where(p => p.StartingNode == imm && p.RelativePath.Elements.Count == 2).ToList();
        Assert.Equal(16, paths.Count);
        Assert.All(paths, p => Assert.Equal(Name(EuromapIds.MachineInformation), p.RelativePath.Elements[0].TargetName));
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-03.3")]
    [Trait("Requirement", "SDS-CMP-32")]
    [MemberData(nameof(PropertyValues))]
    public void A_property_value_is_mapped_by_its_built_in_type(Variant value, Type expected)
    {
        Assert.True(InterfaceDiscovery.TryConvertProperty(value, out var result));

        Assert.IsAssignableFrom(expected, result);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.3")]
    [Trait("Requirement", "SDS-CMP-139")]
    public void A_UInt64_property_above_long_MaxValue_is_converted_as_UInt64()
    {
        const ulong value = (ulong)long.MaxValue + 1;

        Assert.True(InterfaceDiscovery.TryConvertProperty(Variant.From(value), out var result));

        Assert.Equal(value, Assert.IsType<ulong>(result));
    }

    public static TheoryData<Variant, Type> PropertyValues() => new()
    {
        { Variant.From(true), typeof(bool) },
        { Variant.From((ushort)7), typeof(long) },
        { Variant.From(7u), typeof(long) },
        { Variant.From(1.5f), typeof(float) },
        { Variant.From(1.5), typeof(double) },
        { Variant.From(new LocalizedText("en", "Acme")), typeof(string) },
        { Variant.From(DateTimeUtc.Now), typeof(string) },
        { Variant.From((ArrayOf<string>)new[] { "a", "b" }), typeof(JsonArray) }
    };

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.13")]
    [Trait("Requirement", "SDS-EMAP-123")]
    public async Task Temperature_zones_of_present_injection_units_and_moulds_are_named_unit_slash_zone()
    {
        var imm = AddImm("IMM_Acme_12345");
        var injectionUnit = Placeholder(Container(imm, EuromapIds.InjectionUnits), "InjectionUnit_1", _injectionUnitType, EuromapIds.InjectionUnitIsPresent, true);
        var unitZones = Add(injectionUnit, "InjectionUnit_1.TemperatureZones", Name(EuromapIds.InjectionUnitTemperatureZones), ObjectTypeIds.BaseObjectType);
        var machineZoneType = Node("AcmeTemperatureZoneType");
        _types.AddSubtype(machineZoneType, _temperatureZoneType);
        Add(unitZones, "InjectionUnit_1.Zone1", new QualifiedName("TemperatureZone_1", _machine), _temperatureZoneType);
        Add(unitZones, "InjectionUnit_1.Zone2", new QualifiedName("TemperatureZone_2", _machine), machineZoneType);
        Add(unitZones, "InjectionUnit_1.NodeVersion", new QualifiedName("NodeVersion"), VariableTypeIds.PropertyType);
        var mould = Placeholder(Container(imm, EuromapIds.Moulds), "Mould_1", _mouldType, EuromapIds.MouldIsPresent, true);
        var mouldZones = Add(mould, "Mould_1.TemperatureZones", Name(EuromapIds.MouldTemperatureZones), ObjectTypeIds.BaseObjectType);
        Add(mouldZones, "Mould_1.Zone1", new QualifiedName("TemperatureZone_1", _machine), _temperatureZoneType);

        var found = Assert.Single((await Discovery().DiscoverAsync(CancellationToken.None)).Interfaces);

        Assert.Equal(["InjectionUnit_1/TemperatureZone_1", "InjectionUnit_1/TemperatureZone_2"], found.NestedPlaceholders[EuromapIds.InjectionUnits.Name]);
        Assert.Equal(["Mould_1/TemperatureZone_1"], found.NestedPlaceholders[EuromapIds.Moulds.Name]);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.13")]
    [Trait("Requirement", "FDS-CMP-03.4")]
    [Trait("Requirement", "SDS-EMAP-123")]
    public async Task Temperature_zones_of_a_mould_or_injection_unit_that_is_not_present_are_not_listed()
    {
        var imm = AddImm("IMM_Acme_12345");
        var injectionUnit = Placeholder(Container(imm, EuromapIds.InjectionUnits), "InjectionUnit_1", _injectionUnitType, EuromapIds.InjectionUnitIsPresent, false);
        var unitZones = Add(injectionUnit, "InjectionUnit_1.TemperatureZones", Name(EuromapIds.InjectionUnitTemperatureZones), ObjectTypeIds.BaseObjectType);
        Add(unitZones, "InjectionUnit_1.Zone1", new QualifiedName("TemperatureZone_1", _machine), _temperatureZoneType);
        var mould = Placeholder(Container(imm, EuromapIds.Moulds), "Mould_1", _mouldType, EuromapIds.MouldIsPresent, true);
        // The mould's TemperatureZones sits in the IMM2MES namespace, not in the general types namespace, so it is not found.
        var mouldZones = Add(mould, "Mould_1.TemperatureZones", Name(EuromapIds.InjectionUnitTemperatureZones), ObjectTypeIds.BaseObjectType);
        Add(mouldZones, "Mould_1.Zone1", new QualifiedName("TemperatureZone_1", _machine), _temperatureZoneType);

        var found = Assert.Single((await Discovery().DiscoverAsync(CancellationToken.None)).Interfaces);

        Assert.All(found.NestedPlaceholders.Values, Assert.Empty);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-36")]
    [Trait("Requirement", "SDS-CMP-37")]
    public async Task Containers_with_their_children_and_the_NodeVersion_of_each_container_are_recorded()
    {
        var imm = AddImm("IMM_Acme_12345");
        var moulds = Container(imm, EuromapIds.Moulds);
        var mould = Placeholder(moulds, "Mould_1", _mouldType, EuromapIds.MouldIsPresent, true);
        var mouldsVersion = Add(moulds, "Moulds.NodeVersion", new QualifiedName("NodeVersion"), VariableTypeIds.PropertyType);
        var powerUnits = Container(imm, EuromapIds.PowerUnits);
        var powerUnitsVersion = Add(powerUnits, "PowerUnits.NodeVersion", new QualifiedName("NodeVersion"), VariableTypeIds.PropertyType);
        // A NodeVersion of another namespace is not the container's NodeVersion.
        Add(Container(imm, EuromapIds.InjectionUnits), "InjectionUnits.Other", new QualifiedName("NodeVersion", _machine), VariableTypeIds.PropertyType);

        var found = Assert.Single((await Discovery().DiscoverAsync(CancellationToken.None)).Interfaces);

        Assert.Equal([mouldsVersion, powerUnitsVersion], found.NodeVersions);
        Assert.Contains(moulds, found.ContainerNodes);
        Assert.Contains(mould, found.ContainerNodes);
        Assert.Contains(powerUnits, found.ContainerNodes);
        Assert.DoesNotContain(imm, found.ContainerNodes);
        Assert.Equal(["Mould_1"], found.Placeholders[EuromapIds.Moulds.Name]);
    }
}
