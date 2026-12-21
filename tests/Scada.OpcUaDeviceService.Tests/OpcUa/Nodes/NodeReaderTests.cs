using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using static Scada.OpcUaDeviceService.Tests.OpcUa.OpcUaConnectionTests;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Nodes;

public sealed class NodeReaderTests
{
    private static async Task<ValueKind?> ReadKind(FakeViewServices views, FakeAttributeServices attributes)
        => (await NodeReader.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), Guid.Empty, KindNode, CancellationToken.None)).Kind;

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.2")]
    [Trait("Requirement", "SDS-CMP-47")]
    [Trait("Requirement", "SDS-CMP-56")]
    public async Task OptionSetType_variable_gets_the_option_set_converter_with_its_option_set_values()
    {
        var (views, attributes) = KindServices(VariableTypeIds.OptionSetType);
        views.Translation = FakeViewServices.Targets(KindProperty);
        attributes.Values[KindProperty] = new DataValue(Variant.From((ArrayOf<LocalizedText>)new[] { new LocalizedText("en", "Heating"), new LocalizedText("en", "Cooling") }));

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.OptionSet, kind?.Type);
        Assert.Equal(new Dictionary<long, string> { [0] = "Heating", [1] = "Cooling" }, kind!.Names);
        var element = Assert.Single(Assert.Single(views.Translated).RelativePath.Elements.Span.ToArray());
        Assert.Equal((ReferenceTypeIds.HasProperty, new QualifiedName("OptionSetValues")), (element.ReferenceTypeId, element.TargetName));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.3")]
    [Trait("Requirement", "SDS-CMP-50")]
    [Trait("Requirement", "SDS-CMP-56")]
    public async Task MultiStateValueDiscreteType_variable_gets_the_multi_state_converter_with_its_enum_values()
    {
        var (views, attributes) = KindServices(VariableTypeIds.MultiStateValueDiscreteType);
        views.Translation = FakeViewServices.Targets(KindProperty);
        var entry = new EnumValueType { Value = 3, DisplayName = new LocalizedText("en", "Setup") };
        attributes.Values[KindProperty] = new DataValue(Variant.From((ArrayOf<ExtensionObject>)new[] { new ExtensionObject(entry, false) }));

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.MultiState, kind?.Type);
        Assert.Equal(new Dictionary<long, string> { [3] = "Setup" }, kind!.Names);
        Assert.Equal(new QualifiedName("EnumValues"), Assert.Single(Assert.Single(views.Translated).RelativePath.Elements.Span.ToArray()).TargetName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Requirement", "FDS-CMP-04.2")]
    [Trait("Requirement", "SDS-CMP-47")]
    [Trait("Requirement", "SDS-CMP-48")]
    public async Task OptionSetType_variable_without_good_option_set_values_keeps_the_option_set_converter_without_names(bool propertyExists)
    {
        var (views, attributes) = KindServices(VariableTypeIds.OptionSetType);
        if (propertyExists)
        {
            // The property exists, but its read is Bad.
            views.Translation = FakeViewServices.Targets(KindProperty);
        }

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.OptionSet, kind?.Type);
        Assert.Empty(kind!.Names);
        Assert.True(TagValueConverter.TryConvert(new Variant((uint)5), DataType.Int32, kind, out var result));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 5, "names": [] }"""), Assert.IsType<JsonObject>(result)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Requirement", "FDS-CMP-04.3")]
    [Trait("Requirement", "SDS-CMP-50")]
    [Trait("Requirement", "SDS-CMP-51")]
    public async Task MultiStateValueDiscreteType_variable_without_good_enum_values_keeps_the_multi_state_converter_without_names(bool propertyExists)
    {
        var (views, attributes) = KindServices(VariableTypeIds.MultiStateValueDiscreteType);
        if (propertyExists)
        {
            // The property exists, but its read is Bad.
            views.Translation = FakeViewServices.Targets(KindProperty);
        }

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.MultiState, kind?.Type);
        Assert.Empty(kind!.Names);
        Assert.True(TagValueConverter.TryConvert(new Variant(3), DataType.Int32, kind, out var result));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 3, "name": null }"""), Assert.IsType<JsonObject>(result)));
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-04.4")]
    [Trait("Requirement", "FDS-CMP-04.5")]
    [Trait("Requirement", "SDS-CMP-52")]
    [Trait("Requirement", "SDS-CMP-53")]
    [Trait("Requirement", "SDS-CMP-56")]
    [InlineData(290u, (int)ValueKindType.Duration)]
    [InlineData(30u, (int)ValueKindType.Image)]
    [InlineData(2003u, (int)ValueKindType.Image)]
    public async Task Duration_and_image_data_types_get_their_converter(uint dataTypeId, int expected)
    {
        var (views, attributes) = KindServices();
        attributes.Values[KindNode] = new DataValue(Variant.From(new NodeId(dataTypeId)));

        var kind = await ReadKind(views, attributes);

        Assert.Equal((ValueKindType)expected, kind?.Type);
        Assert.Equal(Attributes.DataType, Assert.Single(attributes.Reads).AttributeId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.1")]
    [Trait("Requirement", "SDS-CMP-45")]
    [Trait("Requirement", "SDS-CMP-56")]
    public async Task Enumeration_data_type_gets_the_enumeration_converter_with_its_enum_definition()
    {
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        var dataType = new NodeId(3000u, 1);
        attributes.Values[KindNode] = new DataValue(Variant.From(dataType));
        var definition = new EnumDefinition { Fields = new[] { new EnumField { Value = 1, Name = "Production" } } };
        attributes.Values[dataType] = new DataValue(new Variant(new ExtensionObject(definition, false)));

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.Enumeration, kind?.Type);
        Assert.Equal(new Dictionary<long, string> { [1] = "Production" }, kind!.Names);
        Assert.Equal((dataType, Attributes.DataTypeDefinition), (attributes.Reads[1].NodeId, attributes.Reads[1].AttributeId));
    }

    [Fact]
    [Trait("Requirement", "SDS-CMP-56")]
    public async Task Data_type_without_enum_definition_keeps_the_data_type_conversion()
    {
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        attributes.Values[KindNode] = new DataValue(Variant.From(DataTypeIds.Double));

        Assert.Null(await ReadKind(views, attributes));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    public async Task AnalogItemType_variable_gives_its_engineering_units_and_eu_range_in_one_translate_and_one_read()
    {
        var (views, attributes) = AnalogServices();
        var tagId = Guid.NewGuid();
        var units = new EUInformation { DisplayName = new LocalizedText("en", "°C"), UnitId = 4408652 };
        attributes.Values[UnitsProperty] = new DataValue(new Variant(new ExtensionObject(units, false)));
        attributes.Values[RangeProperty] = new DataValue(new Variant(new ExtensionObject(new Opc.Ua.Range { Low = 0, High = 400 }, false)));

        var (_, analogItem) = await NodeReader.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), tagId, KindNode, CancellationToken.None);

        Assert.Equal(new DiscoveredAnalogItem(tagId, new DiscoveredEngineeringUnits("°C", 4408652), new DiscoveredRange(0, 400)), analogItem);
        Assert.Equal(2, Assert.Single(views.Translated.GroupBy(p => p.StartingNode)).Count());
        Assert.Contains(attributes.Reads, r => r.NodeId == UnitsProperty);
        Assert.Contains(attributes.Reads, r => r.NodeId == RangeProperty);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    public async Task Analog_item_without_its_properties_has_null_engineering_units_and_eu_range()
    {
        var (views, attributes) = AnalogServices();
        var tagId = Guid.NewGuid();

        var (_, analogItem) = await NodeReader.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), tagId, KindNode, CancellationToken.None);

        Assert.Equal(new DiscoveredAnalogItem(tagId, null, null), analogItem);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    public async Task Variable_of_another_type_is_no_analog_item_and_reads_no_properties()
    {
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        attributes.Values[KindNode] = new DataValue(Variant.From(DataTypeIds.Double));

        var (_, analogItem) = await NodeReader.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), Guid.NewGuid(), KindNode, CancellationToken.None);

        Assert.Null(analogItem);
        Assert.Empty(views.Translated);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    public async Task AnalogUnitType_variable_is_an_analog_item_with_its_engineering_units_and_eu_range()
    {
        var (views, attributes) = AnalogServices(VariableTypeIds.AnalogUnitType);
        var tagId = Guid.NewGuid();
        var units = new EUInformation { DisplayName = new LocalizedText("en", "bar"), UnitId = 4342098 };
        attributes.Values[UnitsProperty] = new DataValue(new Variant(new ExtensionObject(units, false)));
        attributes.Values[RangeProperty] = new DataValue(new Variant(new ExtensionObject(new Opc.Ua.Range { Low = 0, High = 2500 }, false)));

        var (_, analogItem) = await NodeReader.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), tagId, KindNode, CancellationToken.None);

        Assert.Equal(new DiscoveredAnalogItem(tagId, new DiscoveredEngineeringUnits("bar", 4342098), new DiscoveredRange(0, 2500)), analogItem);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    public async Task BaseAnalogType_variable_without_its_properties_is_an_analog_item_with_null_properties()
    {
        var (views, attributes) = AnalogServices(VariableTypeIds.BaseAnalogType);
        var tagId = Guid.NewGuid();

        var (_, analogItem) = await NodeReader.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), tagId, KindNode, CancellationToken.None);

        Assert.Equal(new DiscoveredAnalogItem(tagId, null, null), analogItem);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    public async Task Data_item_of_a_non_analog_type_is_no_analog_item_and_reads_no_properties()
    {
        var (views, attributes) = KindServices(VariableTypeIds.TwoStateDiscreteType);
        attributes.Values[KindNode] = new DataValue(Variant.From(DataTypeIds.Boolean));

        var (_, analogItem) = await NodeReader.ReadValueKindAsync(views, attributes, AnalogTypes, NamespacesWith(0), Guid.NewGuid(), KindNode, CancellationToken.None);

        Assert.Null(analogItem);
        Assert.Empty(views.Translated);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.2")]
    [Trait("Requirement", "SDS-CMP-54")]
    public async Task OptionSet_data_type_gets_the_option_set_converter_with_the_names_of_its_definition()
    {
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        var dataType = new NodeId(3001u, 1);
        attributes.Values[KindNode] = new DataValue(Variant.From(dataType));
        var definition = new EnumDefinition { IsOptionSet = true, Fields = new[] { new EnumField { Value = 2, Name = "Heating" } } };
        attributes.Values[dataType] = new DataValue(new Variant(new ExtensionObject(definition, false)));

        var kind = await ReadKind(views, attributes);

        Assert.Equal(ValueKindType.OptionSet, kind?.Type);
        Assert.Equal(new Dictionary<long, string> { [2] = "Heating" }, kind!.Names);
    }
}
