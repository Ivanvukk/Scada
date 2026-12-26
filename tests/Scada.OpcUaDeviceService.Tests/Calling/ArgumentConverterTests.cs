using System.Text.Json;
using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Calling;

public sealed class ArgumentConverterTests
{
    private static readonly IReadOnlyDictionary<long, string> NoNames = new Dictionary<long, string>();
    private readonly FakeMethodSession _server = new();

    private async Task<Variant[]?> ConvertAsync(string inputs, params Argument[] arguments)
    {
        _server.SetStartJobArguments(arguments);
        var elements = JsonSerializer.Deserialize<List<JsonElement>>(inputs)!;
        return await _server.Converter.ConvertAsync(_server.Views, _server.Attributes, FakeMethodSession.StartJob, elements, CancellationToken.None);
    }

    private async Task<Variant> ConvertOneAsync(JsonElement input, NodeId dataType, int valueRank = ValueRanks.Scalar)
    {
        _server.SetStartJobArguments(Argument(dataType, valueRank));
        var converted = await _server.Converter.ConvertAsync(_server.Views, _server.Attributes, FakeMethodSession.StartJob, [input], CancellationToken.None);
        Assert.NotNull(converted);
        return Assert.Single(converted);
    }

    private static Argument Argument(NodeId dataType, int valueRank = ValueRanks.Scalar) => new() { Name = "A", DataType = dataType, ValueRank = valueRank };

    // Serializes a value the read path produced, as it is published in TagValueChanged.value or in outputs.
    private static JsonElement Published(object? value) => JsonSerializer.SerializeToElement(value);

    private static JsonNode? ToJson(Variant value)
    {
        Assert.True(TagValueConverter.TryToJson(value, out var node));
        return node;
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-74")]
    public async Task Inputs_are_converted_in_argument_order_to_the_argument_data_types()
    {
        var converted = await ConvertAsync("[true, -5, 200, 1.5, \"JOB\", \"Hello\"]",
            Argument(DataTypeIds.Boolean), Argument(DataTypeIds.SByte), Argument(DataTypeIds.Byte), Argument(DataTypeIds.Float),
            Argument(DataTypeIds.String), Argument(DataTypeIds.LocalizedText));

        Assert.NotNull(converted);
        Assert.Equal(true, converted[0].AsBoxedObject());
        Assert.Equal((sbyte)-5, converted[1].AsBoxedObject());
        Assert.Equal((byte)200, converted[2].AsBoxedObject());
        Assert.Equal(1.5f, converted[3].AsBoxedObject());
        Assert.Equal("JOB", converted[4].AsBoxedObject());
        Assert.Equal("Hello", Assert.IsType<LocalizedText>(converted[5].AsBoxedObject()).Text);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-74")]
    public async Task Method_without_InputArguments_takes_no_inputs()
    {
        var converted = await _server.Converter.ConvertAsync(_server.Views, _server.Attributes, FakeMethodSession.Reset, [], CancellationToken.None);

        Assert.NotNull(converted);
        Assert.Empty(converted);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-74")]
    public async Task Array_input_of_a_one_dimensional_argument_is_a_typed_array()
    {
        var converted = await ConvertAsync("[[1, 2, 3], [\"a\", \"b\"]]",
            Argument(DataTypeIds.Int32, ValueRanks.OneDimension), Argument(DataTypeIds.String, ValueRanks.OneDimension));

        Assert.NotNull(converted);
        Assert.Equal(TypeInfo.Arrays.Int32, converted[0].TypeInfo);
        Assert.Equal(new[] { 1, 2, 3 }, converted[0].GetInt32Array(default).ToArray());
        Assert.Equal(TypeInfo.Arrays.String, converted[1].TypeInfo);
        Assert.Equal(new[] { "a", "b" }, converted[1].GetStringArray(default).ToArray());
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-74")]
    [Trait("Requirement", "SDS-CMP-85")]
    [InlineData("[[1]]", ValueRanks.Scalar)]
    [InlineData("[1]", ValueRanks.OneDimension)]
    [InlineData("[[1, \"x\"]]", ValueRanks.OneDimension)]
    [InlineData("[[[1]]]", 2)]
    public async Task Input_whose_shape_does_not_match_the_ValueRank_cannot_be_converted(string inputs, int valueRank)
        => Assert.Null(await ConvertAsync(inputs, Argument(DataTypeIds.Int32, valueRank)));

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-85")]
    [InlineData("[]")]
    [InlineData("[1, 2]")]
    [InlineData("[256]")]
    [InlineData("[null]")]
    [InlineData("[{ \"name\": \"On\" }]")]
    public async Task Wrong_count_range_or_shape_cannot_be_converted(string inputs)
        => Assert.Null(await ConvertAsync(inputs, Argument(DataTypeIds.Byte)));

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-142")]
    [InlineData("i=1")]
    [InlineData("i=11")]
    [InlineData("i=12")]
    [InlineData("i=13")]
    [InlineData("i=15")]
    [InlineData("ns=2;i=6001")]
    public async Task Top_level_null_input_cannot_be_converted(string dataType)
        => Assert.Null(await ConvertAsync("[null]", Argument(NodeId.Parse(dataType))));

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-141")]
    public async Task Null_structure_field_keeps_its_default_value()
    {
        var converted = await ConvertAsync("[{ \"X\": null }]", Argument(ComplexTypeFixtures.Inner));

        Assert.NotNull(converted);
        var extension = Assert.IsType<ExtensionObject>(Assert.Single(converted).AsBoxedObject());
        Assert.True(extension.TryGetValue(out IEncodeable? body));
        Assert.Equal(0, ((IStructure)body!)[0].AsBoxedObject());
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-75")]
    [Trait("Requirement", "SDS-CMP-85")]
    [InlineData("[\"not base64!\"]", "i=15")]
    [InlineData("[\"yesterday\"]", "i=13")]
    [InlineData("[{ \"value\": 1 }]", "i=7594")]
    public async Task Input_not_in_a_published_shape_cannot_be_converted(string inputs, string dataType)
        => Assert.Null(await ConvertAsync(inputs, Argument(NodeId.Parse(dataType))));

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-74")]
    [Trait("Requirement", "SDS-CMP-75")]
    [MemberData(nameof(PublishedScalars))]
    public async Task Scalar_published_by_the_read_path_converts_back_to_the_server_value(Variant value, NodeId dataType)
    {
        var converted = await ConvertOneAsync(Published(ToJson(value)), dataType);

        Assert.Equal(value.TypeInfo, converted.TypeInfo);
        Assert.Equal(value.AsBoxedObject(), converted.AsBoxedObject());
    }

    public static TheoryData<Variant, NodeId> PublishedScalars() => new()
    {
        { Variant.From(true), DataTypeIds.Boolean },
        { Variant.From((short)-300), DataTypeIds.Int16 },
        { Variant.From((ushort)65000), DataTypeIds.UInt16 },
        { Variant.From(-70000), DataTypeIds.Int32 },
        { Variant.From(4000000000u), DataTypeIds.UInt32 },
        { Variant.From(-5000000000L), DataTypeIds.Int64 },
        { Variant.From(18000000000000000000UL), DataTypeIds.UInt64 },
        { Variant.From(0.25f), DataTypeIds.Float },
        { Variant.From(1234.5678), DataTypeIds.Double },
        { Variant.From("JOB-42"), DataTypeIds.String },
        { Variant.From(DateTimeUtc.From(new DateTime(2026, 12, 21, 9, 30, 0, 125, DateTimeKind.Utc))), DataTypeIds.UtcTime }
    };

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-75")]
    public async Task Published_enumeration_converts_back_to_its_integer()
    {
        Assert.True(EnumerationConverter.TryConvert(1, new Dictionary<long, string> { [1] = "On" }, out var published));

        var converted = await ConvertOneAsync(Published(published), ComplexTypeFixtures.Mode);

        Assert.Equal(TypeInfo.Scalars.Int32, converted.TypeInfo);
        Assert.Equal(1, converted.AsBoxedObject());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-75")]
    public async Task Published_option_set_converts_back_to_its_value()
    {
        Assert.True(OptionSetConverter.TryConvert(5u, new Dictionary<long, string> { [0] = "Heating", [2] = "Cooling" }, out var published));

        var converted = await ConvertOneAsync(Published(published), DataTypeIds.UInt32);

        Assert.Equal(5u, converted.AsBoxedObject());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-75")]
    public async Task Published_multi_state_value_converts_back_to_its_value()
    {
        Assert.True(MultiStateConverter.TryConvert((byte)2, NoNames, out var published));

        var converted = await ConvertOneAsync(Published(published), DataTypeIds.Byte);

        Assert.Equal((byte)2, converted.AsBoxedObject());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-75")]
    public async Task Published_duration_converts_back_to_the_double_in_milliseconds()
    {
        Assert.True(TagValueConverter.TryConvert(Variant.From(1500.25), DataType.Double, new ValueKind(ValueKindType.Duration, NoNames), out var published));

        var converted = await ConvertOneAsync(Published(published), DataTypeIds.Duration);

        Assert.Equal(1500.25, converted.AsBoxedObject());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-75")]
    public async Task Published_image_converts_back_to_the_byte_string()
    {
        var image = ByteString.From([0x89, 0x50, 0x4E, 0x47, 0xFF]);
        Assert.True(TagValueConverter.TryConvert(Variant.From(image), DataType.String, new ValueKind(ValueKindType.Image, NoNames), out var published));

        var converted = await ConvertOneAsync(Published(published), DataTypeIds.ImagePNG);

        Assert.Equal(image, Assert.IsType<ByteString>(converted.AsBoxedObject()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-74")]
    [Trait("Requirement", "SDS-CMP-75")]
    public async Task Published_array_converts_back_to_the_typed_array()
    {
        var value = Variant.From((ArrayOf<double>)new[] { 1.5, -2.25 });

        var converted = await ConvertOneAsync(Published(ToJson(value)), DataTypeIds.Double, ValueRanks.OneDimension);

        Assert.Equal(TypeInfo.Arrays.Double, converted.TypeInfo);
        Assert.Equal(new[] { 1.5, -2.25 }, converted.GetDoubleArray(default).ToArray());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "FDS-CMP-07.7")]
    [Trait("Requirement", "SDS-CMP-75")]
    [Trait("Requirement", "SDS-CMP-76")]
    [Trait("Requirement", "SDS-CMP-260")]
    [Trait("Requirement", "SDS-OPC-382")]
    public async Task Published_structure_converts_back_to_an_ExtensionObject_of_the_registered_type()
    {
        var job = ComplexTypeFixtures.NewJob("JOB-42", 3, 1, -7, [1.5, 2.5], new DateTime(2026, 12, 21, 9, 30, 0, DateTimeKind.Utc), [0x89, 0x50, 0x4E, 0x47]);
        var published = ToJson(Variant.From(new ExtensionObject((IEncodeable)job, false)));
        Assert.Equal(-7, published!["Inner"]!["X"]!.GetValue<long>());
        Assert.Equal("iVBORw==", published["Data"]!.GetValue<string>());

        var converted = await ConvertOneAsync(Published(published), ComplexTypeFixtures.Job);

        Assert.Equal(TypeInfo.Scalars.ExtensionObject, converted.TypeInfo);
        var extension = Assert.IsType<ExtensionObject>(converted.AsBoxedObject());
        Assert.True(extension.TryGetValue(out IEncodeable? body));
        Assert.IsType(ComplexTypeFixtures.JobType.Type, body);
        Assert.True(JsonNode.DeepEquals(published, ToJson(converted)));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.7")]
    [Trait("Requirement", "SDS-CMP-74")]
    [Trait("Requirement", "SDS-CMP-76")]
    [Trait("Requirement", "SDS-CMP-260")]
    public async Task Published_array_of_structures_converts_back_to_ExtensionObjects_of_the_registered_type()
    {
        var when = new DateTime(2026, 12, 21, 9, 30, 0, DateTimeKind.Utc);
        var jobs = new[] { ComplexTypeFixtures.NewJob("A", 1, 0, 1, [], when, []), ComplexTypeFixtures.NewJob("B", 2, 1, 2, [3.5], when, [0x01]) };
        var published = ToJson(Variant.From((ArrayOf<ExtensionObject>)jobs.Select(j => new ExtensionObject((IEncodeable)j, false)).ToArray()));

        var converted = await ConvertOneAsync(Published(published), ComplexTypeFixtures.Job, ValueRanks.OneDimension);

        Assert.Equal(TypeInfo.Arrays.ExtensionObject, converted.TypeInfo);
        Assert.All(converted.GetExtensionObjectArray(default).ToArray()!, e =>
        {
            Assert.True(e.TryGetValue(out IEncodeable? body));
            Assert.IsType(ComplexTypeFixtures.JobType.Type, body);
        });
        Assert.True(JsonNode.DeepEquals(published, ToJson(converted)));
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-76")]
    [Trait("Requirement", "SDS-CMP-85")]
    [InlineData("[{ \"X\": 1 }]", true)]
    [InlineData("[{ \"Y\": 1 }]", false)]
    [InlineData("[{ \"X\": \"one\" }]", false)]
    [InlineData("[{ \"X\": 3000000000 }]", false)]
    [InlineData("[1]", false)]
    public async Task Structure_input_needs_every_field_in_its_data_type(string inputs, bool converts)
        => Assert.Equal(converts, await ConvertAsync(inputs, Argument(ComplexTypeFixtures.Inner)) is not null);

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.7")]
    [Trait("Requirement", "SDS-CMP-262")]
    [Trait("Requirement", "SDS-CMP-263")]
    public async Task Published_time_zone_converts_back_to_a_TimeZoneDataType()
    {
        var published = ToJson(Variant.From(new ExtensionObject(new TimeZoneDataType { Offset = -210, DaylightSavingInOffset = true }, false)));

        var converted = await ConvertOneAsync(Published(published), DataTypeIds.TimeZoneDataType);

        var extension = Assert.IsType<ExtensionObject>(converted.AsBoxedObject());
        Assert.True(extension.TryGetValue(out IEncodeable? body));
        var zone = Assert.IsType<TimeZoneDataType>(body);
        Assert.Equal(-210, zone.Offset);
        Assert.True(zone.DaylightSavingInOffset);
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-262")]
    [Trait("Requirement", "SDS-CMP-263")]
    [InlineData("[1]")]
    [InlineData("[{ \"Offset\": 60 }]")]
    [InlineData("[{ \"DaylightSavingInOffset\": true }]")]
    [InlineData("[{ \"Offset\": \"60\", \"DaylightSavingInOffset\": true }]")]
    [InlineData("[{ \"Offset\": 40000, \"DaylightSavingInOffset\": true }]")]
    [InlineData("[{ \"Offset\": 60, \"DaylightSavingInOffset\": 1 }]")]
    public async Task Time_zone_input_needs_both_fields_in_their_data_type(string inputs)
        => Assert.Null(await ConvertAsync(inputs, Argument(DataTypeIds.TimeZoneDataType)));

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-76")]
    [Trait("Requirement", "SDS-CMP-85")]
    public async Task Structure_of_a_data_type_without_a_registered_type_cannot_be_converted()
        => Assert.Null(await ConvertAsync("[{ \"X\": 1 }]", Argument(ComplexTypeFixtures.Unregistered)));
}
