using System.Globalization;
using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class TagValueConverterTests
{
    private static object? Convert(object? source, DataType dataType)
    {
        Assert.True(TagValueConverter.TryConvert(source, dataType, out var result));
        return result;
    }

    private static void AssertFails(object? source, DataType dataType)
    {
        Assert.False(TagValueConverter.TryConvert(source, dataType, out var result));
        Assert.Null(result);
    }

    private static T WithCulture<T>(string culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.8")]
    [Trait("Requirement", "SDS-OPC-215")]
    [InlineData(2.5, 3)]
    [InlineData(-2.5, -3)]
    [InlineData(0.5, 1)]
    [InlineData(1.5, 2)]
    [InlineData(2.4, 2)]
    [InlineData(-2.6, -3)]
    public void Double_to_integer_rounds_half_away_from_zero(double source, int expected)
    {
        Assert.Equal(expected, Convert(source, DataType.Int32));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.8")]
    [Trait("Requirement", "SDS-OPC-215")]
    public void Float_and_decimal_to_integer_round_half_away_from_zero()
    {
        Assert.Equal(3, Convert(2.5f, DataType.Int32));
        Assert.Equal(-3, Convert(-2.5f, DataType.Int32));
        Assert.Equal((short)3, Convert(2.5m, DataType.Int16));
        Assert.Equal((short)-3, Convert(-2.5m, DataType.Int16));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.8")]
    [Trait("Requirement", "SDS-OPC-215")]
    public void Integer_rounding_differs_from_Convert_ChangeType_half_to_even()
    {
        Assert.Equal(2, System.Convert.ChangeType(2.5, typeof(int), CultureInfo.InvariantCulture));

        Assert.Equal(3, Convert(2.5, DataType.Int32));
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.8")]
    [Trait("Requirement", "SDS-OPC-216")]
    [InlineData("2.5", 3L)]
    [InlineData("-2.5", -3L)]
    [InlineData("1e2", 100L)]
    [InlineData(" 41.49 ", 41L)]
    public void String_to_integer_is_parsed_as_invariant_decimal_then_rounded(string source, long expected)
    {
        var result = WithCulture("de-DE", () => Convert(source, DataType.Int64));

        Assert.Equal(expected, result);
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-217")]
    [Trait("Requirement", "SDS-OPC-218")]
    [InlineData(255.5, DataType.Byte)]
    [InlineData(-0.5, DataType.Byte)]
    [InlineData(32767.5, DataType.Int16)]
    [InlineData(-32768.5, DataType.Int16)]
    [InlineData(2147483647.5, DataType.Int32)]
    [InlineData(1e19, DataType.Int64)]
    [InlineData(double.NaN, DataType.Int32)]
    [InlineData(double.PositiveInfinity, DataType.Int64)]
    public void Value_outside_the_integer_range_is_a_conversion_failure(double source, DataType dataType)
    {
        AssertFails(source, dataType);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-217")]
    [Trait("Requirement", "SDS-OPC-218")]
    public void Integer_and_string_sources_outside_the_range_are_conversion_failures()
    {
        AssertFails(4_000_000_000u, DataType.Int32);
        AssertFails(ulong.MaxValue, DataType.Int64);
        AssertFails(-1, DataType.Byte);
        AssertFails("70000", DataType.Int16);
        AssertFails("1e40", DataType.Int64);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-217")]
    public void Integer_sources_inside_the_range_narrow_exactly()
    {
        Assert.Equal((byte)200, Convert(200, DataType.Byte));
        Assert.Equal(long.MaxValue, Convert((ulong)long.MaxValue, DataType.Int64));
        Assert.Equal((short)-5, Convert((sbyte)-5, DataType.Int16));
        Assert.Equal((byte)255, Convert(255.4, DataType.Byte));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-219")]
    public void Finite_value_that_becomes_infinite_float_is_a_conversion_failure()
    {
        AssertFails(1e39, DataType.Float);
        AssertFails(-1e39, DataType.Float);
        AssertFails("1e39", DataType.Float);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-219")]
    public void Finite_float_values_pass()
    {
        Assert.Equal(1.5f, Convert(1.5, DataType.Float));
        Assert.Equal(float.MaxValue, Convert((double)float.MaxValue, DataType.Float));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-87")]
    public void Non_integer_types_use_change_type_with_invariant_culture()
    {
        WithCulture("de-DE", () =>
        {
            Assert.Equal(5.0, Convert(5, DataType.Double));
            Assert.Equal(1.25, Convert("1.25", DataType.Double));
            Assert.Equal("1.5", Convert(1.5, DataType.String));
            Assert.Equal(true, Convert("true", DataType.Boolean));
            Assert.Equal(true, Convert(1, DataType.Boolean));
            return 0;
        });
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.2")]
    [Trait("Requirement", "SDS-OPC-87")]
    public void Unparsable_string_is_a_conversion_failure()
    {
        AssertFails("abc", DataType.Double);
        AssertFails("abc", DataType.Int32);
        AssertFails("maybe", DataType.Boolean);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.13")]
    [Trait("Requirement", "SDS-OPC-88")]
    public void Localized_text_is_converted_to_its_text()
    {
        Assert.True(TagValueConverter.TryConvert(new Variant(new LocalizedText("en", "Running")), DataType.String, out var result));

        Assert.Equal("Running", result);
    }

    public static TheoryData<Variant> EmptyLocalizedTexts() => new()
    {
        new Variant(LocalizedText.Null),
        new Variant(new LocalizedText("en", string.Empty)),
        new Variant(new LocalizedText("en", (string?)null))
    };

    [Theory]
    [MemberData(nameof(EmptyLocalizedTexts))]
    [Trait("Requirement", "FDS-OPC-14.13")]
    [Trait("Requirement", "FDS-OPC-14.16")]
    [Trait("Requirement", "SDS-OPC-88")]
    [Trait("Requirement", "SDS-OPC-305")]
    public void Empty_or_missing_localized_text_is_converted_to_an_empty_string_not_null(Variant value)
    {
        Assert.True(TagValueConverter.TryConvert(value, DataType.String, out var result));

        Assert.Equal(string.Empty, result);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.14")]
    [Trait("Requirement", "SDS-OPC-88")]
    public void Date_time_is_converted_to_an_iso_8601_utc_string()
    {
        var source = new DateTimeUtc(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        Assert.True(TagValueConverter.TryConvert(new Variant(source), DataType.String, out var result));

        Assert.Equal("2026-01-02T03:04:05.0000000Z", result);
    }

    private static JsonNode ConvertToJson(Variant value, DataType dataType = DataType.Json)
    {
        Assert.True(TagValueConverter.TryConvert(value, dataType, out var result));
        return Assert.IsAssignableFrom<JsonNode>(result);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.17")]
    [Trait("Requirement", "SDS-OPC-319")]
    public void Array_is_converted_to_a_json_array_of_its_elements()
    {
        var json = ConvertToJson(new Variant(new ArrayOf<double>(new[] { 1.5, 2.0, -3.25 })));

        Assert.Equal("[1.5,2,-3.25]", json.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.17")]
    [Trait("Requirement", "SDS-OPC-319")]
    [Trait("Requirement", "SDS-OPC-88")]
    public void Array_elements_are_converted_as_scalar_text_and_time_values_are()
    {
        var texts = ConvertToJson(new Variant(new ArrayOf<LocalizedText>(new[] { new LocalizedText("en", "Run"), new LocalizedText("en", (string?)null) })));
        var times = ConvertToJson(new Variant(new ArrayOf<DateTimeUtc>(new[] { new DateTimeUtc(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)) })));

        Assert.Equal("[\"Run\",\"\"]", texts.ToJsonString());
        Assert.Equal("[\"2026-01-02T03:04:05.0000000Z\"]", times.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "SDS-OPC-320")]
    public void Structure_is_converted_to_a_json_object_with_one_member_per_field()
    {
        var structure = new FakeStructure(("Top", new Variant(153)), ("Pressure", new Variant(100.5)), ("Name", new Variant("Boiler")));

        var json = ConvertToJson(new Variant(structure.ToExtensionObject()));

        Assert.Equal("{\"Top\":153,\"Pressure\":100.5,\"Name\":\"Boiler\"}", json.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.20")]
    [Trait("Requirement", "FDS-OPC-14.21")]
    [Trait("Requirement", "SDS-OPC-323")]
    public void Nested_structures_arrays_and_arrays_of_structures_become_nested_json()
    {
        var temperature = new FakeStructure(("Top", new Variant(1)), ("Bottom", new Variant(2)));
        var boiler = new FakeStructure(
            ("Temperature", new Variant(temperature.ToExtensionObject())),
            ("Levels", new Variant(new ArrayOf<int>(new[] { 3, 4 }))));
        var pumps = new ArrayOf<ExtensionObject>(new[]
        {
            new FakeStructure(("On", new Variant(true))).ToExtensionObject(),
            new FakeStructure(("On", new Variant(false))).ToExtensionObject()
        });

        Assert.Equal("{\"Temperature\":{\"Top\":1,\"Bottom\":2},\"Levels\":[3,4]}", ConvertToJson(new Variant(boiler.ToExtensionObject())).ToJsonString());
        Assert.Equal("[{\"On\":true},{\"On\":false}]", ConvertToJson(new Variant(pumps)).ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-382")]
    public void Scalar_byte_string_is_published_as_a_base64_string()
    {
        Assert.True(TagValueConverter.TryConvert(Variant.From(ByteString.From([0x89, 0x50, 0x4E, 0x47])), DataType.String, out var result));

        Assert.Equal("iVBORw==", result);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.17")]
    [Trait("Requirement", "SDS-OPC-382")]
    [Trait("Requirement", "SDS-OPC-319")]
    public void Array_of_byte_strings_is_a_json_array_of_base64_strings()
    {
        var json = ConvertToJson(Variant.From(new ArrayOf<ByteString>(new[] { ByteString.From([0x89, 0x50, 0x4E, 0x47]), ByteString.From([0x01]) })));

        Assert.Equal("[\"iVBORw==\",\"AQ==\"]", json.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "SDS-OPC-382")]
    [Trait("Requirement", "SDS-OPC-320")]
    public void Byte_string_field_of_a_structure_is_a_base64_string()
    {
        var structure = new FakeStructure(("Id", new Variant(1)), ("Image", Variant.From(ByteString.From([0x89, 0x50, 0x4E, 0x47]))));

        var json = ConvertToJson(new Variant(structure.ToExtensionObject()));

        Assert.Equal("{\"Id\":1,\"Image\":\"iVBORw==\"}", json.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "SDS-OPC-382")]
    [Trait("Requirement", "SDS-OPC-343")]
    public void Byte_string_field_of_a_standard_structure_is_a_base64_string()
    {
        var optionSet = new OptionSet { Value = ByteString.From([0x89, 0x50, 0x4E, 0x47]), ValidBits = ByteString.From([0x01]) };

        var json = Assert.IsType<JsonObject>(ConvertToJson(new Variant(new ExtensionObject(optionSet))));

        Assert.Equal("iVBORw==", json["Value"]!.GetValue<string>());
        Assert.Equal("AQ==", json["ValidBits"]!.GetValue<string>());
    }

    private static Argument NewArgument(string name) => new()
    {
        Name = name,
        DataType = DataTypeIds.UInt32,
        ValueRank = ValueRanks.OneDimension,
        ArrayDimensions = new ArrayOf<uint>(new uint[] { 0 }),
        Description = new LocalizedText("en", "Handles")
    };

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "SDS-OPC-343")]
    [Trait("Requirement", "SDS-OPC-344")]
    public void Standard_argument_structure_is_a_json_object_with_one_member_per_field()
    {
        var json = Assert.IsType<JsonObject>(ConvertToJson(new Variant(new ExtensionObject(NewArgument("ServerHandles")))));

        Assert.Equal(["Name", "DataType", "ValueRank", "ArrayDimensions", "Description"], json.Select(m => m.Key));
        Assert.Equal("ServerHandles", json["Name"]!.GetValue<string>());
        Assert.Equal(1, json["ValueRank"]!.GetValue<int>());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "SDS-OPC-344")]
    public void Standard_structure_with_default_fields_keeps_one_member_per_field()
    {
        var json = Assert.IsType<JsonObject>(ConvertToJson(new Variant(new ExtensionObject(new Argument { Name = "X" }))));

        Assert.Equal(["Name", "DataType", "ValueRank", "ArrayDimensions", "Description"], json.Select(m => m.Key));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.21")]
    [Trait("Requirement", "SDS-OPC-343")]
    [Trait("Requirement", "SDS-OPC-323")]
    public void Array_of_standard_argument_structures_is_a_json_array_of_json_objects()
    {
        var arguments = new ArrayOf<ExtensionObject>(new[]
        {
            new ExtensionObject(NewArgument("ServerHandles")),
            new ExtensionObject(NewArgument("ClientHandles"))
        });

        var json = Assert.IsType<JsonArray>(ConvertToJson(new Variant(arguments)));

        Assert.Equal(["ServerHandles", "ClientHandles"], json.Select(e => Assert.IsType<JsonObject>(e)["Name"]!.GetValue<string>()));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.20")]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "SDS-OPC-323")]
    [Trait("Requirement", "SDS-OPC-344")]
    public void Nested_fields_of_a_standard_structure_are_nested_json()
    {
        var json = Assert.IsType<JsonObject>(ConvertToJson(new Variant(new ExtensionObject(NewArgument("ServerHandles")))));

        Assert.Equal("[0]", Assert.IsType<JsonArray>(json["ArrayDimensions"]).ToJsonString());
        Assert.IsType<JsonObject>(json["Description"]);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "SDS-OPC-343")]
    [Trait("Requirement", "SDS-OPC-323")]
    public void Standard_structure_inside_a_decoded_structure_field_is_a_json_object()
    {
        var outer = new FakeStructure(("Argument", new Variant(new ExtensionObject(NewArgument("In")))));

        var json = Assert.IsType<JsonObject>(ConvertToJson(new Variant(outer.ToExtensionObject())));

        Assert.Equal("In", Assert.IsType<JsonObject>(json["Argument"])["Name"]!.GetValue<string>());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.24")]
    [Trait("Requirement", "SDS-OPC-345")]
    public void Contains_structure_reports_a_structure_as_scalar_or_array_element()
    {
        Assert.True(TagValueConverter.ContainsStructure(new Variant(new ExtensionObject())));
        Assert.True(TagValueConverter.ContainsStructure(new Variant(new ArrayOf<ExtensionObject>(new[] { new ExtensionObject(NewArgument("A")) }))));
        Assert.True(TagValueConverter.ContainsStructure(new Variant(new ArrayOf<Variant>(new[] { new Variant(1), new Variant(new ExtensionObject()) }))));
        Assert.False(TagValueConverter.ContainsStructure(new Variant(1.0)));
        Assert.False(TagValueConverter.ContainsStructure(new Variant(new ArrayOf<double>(new[] { 1.0, double.NaN }))));
        Assert.False(TagValueConverter.ContainsStructure(Variant.Null));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.22")]
    [Trait("Requirement", "SDS-OPC-324")]
    public void Json_data_type_follows_string_and_keeps_the_existing_numbers()
    {
        var names = Enum.GetNames<DataType>();

        Assert.Equal(nameof(DataType.Json), names[(int)DataType.String + 1]);
        Assert.Equal((int)DataType.String + 1, (int)DataType.Json);
    }

    [Theory]
    [InlineData(DataType.Json)]
    [InlineData(DataType.Double)]
    [InlineData(DataType.String)]
    [Trait("Requirement", "FDS-OPC-14.22")]
    [Trait("Requirement", "SDS-OPC-325")]
    public void Json_value_is_returned_as_is_without_conversion_to_the_data_type(DataType dataType)
    {
        var json = ConvertToJson(new Variant(new ArrayOf<int>(new[] { 7, 8 })), dataType);

        Assert.IsType<JsonArray>(json);
        Assert.Equal("[7,8]", json.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.2")]
    [Trait("Requirement", "FDS-OPC-14.18")]
    [Trait("Requirement", "SDS-OPC-320")]
    public void Structure_without_decoded_fields_is_a_conversion_failure()
    {
        Assert.False(TagValueConverter.TryConvert(new Variant(new ExtensionObject()), DataType.Json, out var result));
        Assert.Null(result);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.9")]
    [Trait("Requirement", "SDS-OPC-241")]
    [Trait("Requirement", "SDS-OPC-319")]
    public void Array_with_a_non_finite_element_is_a_conversion_failure()
    {
        Assert.False(TagValueConverter.TryConvert(new Variant(new ArrayOf<double>(new[] { 1.0, double.NaN })), DataType.Json, out var result));
        Assert.Null(result);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-87")]
    public void Scalar_variant_is_converted_to_the_tag_type()
    {
        Assert.True(TagValueConverter.TryConvert(new Variant(42.0f), DataType.Double, out var result));
        Assert.Equal(42.0, result);

        Assert.True(TagValueConverter.TryConvert(Variant.Null, DataType.Double, out result));
        Assert.Null(result);
    }

    public static TheoryData<object, DataType> NonFiniteSources()
    {
        var data = new TheoryData<object, DataType>();
        foreach (var dataType in Enum.GetValues<DataType>())
        {
            data.Add(double.NaN, dataType);
            data.Add(double.PositiveInfinity, dataType);
            data.Add(double.NegativeInfinity, dataType);
            data.Add(float.NaN, dataType);
            data.Add(float.PositiveInfinity, dataType);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(NonFiniteSources))]
    [Trait("Requirement", "FDS-OPC-14.9")]
    [Trait("Requirement", "SDS-OPC-241")]
    public void Non_finite_source_is_a_conversion_failure_for_every_data_type(object source, DataType dataType)
        => AssertFails(source, dataType);

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.9")]
    [Trait("Requirement", "SDS-OPC-241")]
    public void Nan_source_for_a_boolean_tag_is_not_true()
    {
        Assert.False(TagValueConverter.TryConvert(new Variant(double.NaN), DataType.Boolean, out var result));
        Assert.Null(result);
    }

    [Theory]
    [InlineData("NaN", DataType.Float)]
    [InlineData("Infinity", DataType.Float)]
    [InlineData("-Infinity", DataType.Float)]
    [InlineData("NaN", DataType.Double)]
    [InlineData("Infinity", DataType.Double)]
    [InlineData("1e309", DataType.Double)]
    [Trait("Requirement", "FDS-OPC-14.9")]
    [Trait("Requirement", "SDS-OPC-242")]
    public void Non_finite_float_or_double_result_is_a_conversion_failure(string source, DataType dataType)
        => AssertFails(source, dataType);

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-242")]
    public void Non_finite_text_stays_text_for_a_string_tag()
        => Assert.Equal("NaN", Convert("NaN", DataType.String));

    [Theory]
    [InlineData(DataType.Byte, (byte)1, (byte)0)]
    [InlineData(DataType.Int16, (short)1, (short)0)]
    [InlineData(DataType.Int32, 1, 0)]
    [InlineData(DataType.Int64, 1L, 0L)]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-252")]
    public void Boolean_to_integer_is_1_for_true_and_0_for_false(DataType dataType, object one, object zero)
    {
        Assert.Equal(one, Convert(true, dataType));
        Assert.Equal(zero, Convert(false, dataType));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-253")]
    public void Byte_is_unsigned_from_0_to_255()
    {
        Assert.Equal((byte)0, Convert(0, DataType.Byte));
        Assert.Equal((byte)255, Convert(255.0, DataType.Byte));
        AssertFails(-1, DataType.Byte);
        AssertFails(256, DataType.Byte);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-380")]
    [Trait("Requirement", "SDS-OPC-381")]
    public void Unsigned_types_are_appended_after_Json_and_convert_to_unsigned_CLR_types()
    {
        Assert.Equal(9, (int)DataType.UInt16);
        Assert.Equal(10, (int)DataType.UInt32);
        Assert.Equal(11, (int)DataType.UInt64);
        Assert.Equal((ushort)65535, Convert(65535, DataType.UInt16));
        Assert.Equal(4294967295u, Convert(4294967295L, DataType.UInt32));
        Assert.Equal(42ul, Convert("42", DataType.UInt64));
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.8")]
    [Trait("Requirement", "SDS-OPC-381")]
    [InlineData(2.5, DataType.UInt16, 3ul)]
    [InlineData(2.4, DataType.UInt32, 2ul)]
    [InlineData(-0.4, DataType.UInt64, 0ul)]
    [InlineData(65534.5, DataType.UInt16, 65535ul)]
    public void Unsigned_types_round_half_away_from_zero(double source, DataType dataType, ulong expected)
    {
        Assert.Equal(expected, System.Convert.ToUInt64(Convert(source, dataType), CultureInfo.InvariantCulture));
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-381")]
    [InlineData(-1, DataType.UInt16)]
    [InlineData(-0.5, DataType.UInt32)]
    [InlineData(-1, DataType.UInt64)]
    [InlineData(65535.5, DataType.UInt16)]
    [InlineData(4294967296.0, DataType.UInt32)]
    [InlineData(18446744073709551616.0, DataType.UInt64)]
    public void Unsigned_value_out_of_range_is_a_conversion_failure(double source, DataType dataType)
    {
        AssertFails(source, dataType);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-381")]
    public void UInt64_converts_values_above_Int64_max_up_to_UInt64_max()
    {
        Assert.Equal(ulong.MaxValue, Convert(ulong.MaxValue, DataType.UInt64));
        Assert.Equal(ulong.MaxValue, Convert("18446744073709551615", DataType.UInt64));
        Assert.Equal(9223372036854775808ul, Convert(9223372036854775808m, DataType.UInt64));
        AssertFails("18446744073709551616", DataType.UInt64);
        AssertFails(long.MinValue, DataType.UInt64);
        AssertFails(ulong.MaxValue, DataType.UInt32);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-381")]
    public void Server_UInt64_variant_above_Int64_max_converts_to_UInt64()
    {
        Assert.True(TagValueConverter.TryConvert(new Variant(ulong.MaxValue), DataType.UInt64, out var result));
        Assert.Equal(ulong.MaxValue, result);
    }

    private static readonly IReadOnlyDictionary<long, string> NoNames = new Dictionary<long, string>();

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.4")]
    [Trait("Requirement", "SDS-CMP-52")]
    [Trait("Requirement", "SDS-CMP-56")]
    public void Duration_is_published_as_the_double_in_milliseconds()
    {
        Assert.True(TagValueConverter.TryConvert(new Variant(1500.25), DataType.Int32, new ValueKind(ValueKindType.Duration, NoNames), out var result));

        Assert.Equal(1500.25, result);
        Assert.Equal("1500.25", System.Text.Json.JsonSerializer.Serialize(result));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.5")]
    [Trait("Requirement", "SDS-CMP-53")]
    [Trait("Requirement", "SDS-CMP-56")]
    public void Image_byte_string_is_published_as_a_base64_string()
    {
        var value = Variant.From(new ByteString(new byte[] { 0x89, 0x50, 0x4E, 0x47 }));

        Assert.True(TagValueConverter.TryConvert(value, DataType.String, new ValueKind(ValueKindType.Image, NoNames), out var result));

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, Assert.IsType<byte[]>(result));
        Assert.Equal("\"iVBORw==\"", System.Text.Json.JsonSerializer.Serialize(result, Scada.OpcUaDeviceService.Messaging.MessageSerializer.Options));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.7")]
    [Trait("Requirement", "SDS-CMP-46")]
    [Trait("Requirement", "SDS-CMP-56")]
    public void Enumeration_kind_publishes_the_json_object_instead_of_the_data_type_conversion()
    {
        var kind = new ValueKind(ValueKindType.Enumeration, new Dictionary<long, string> { [1] = "Production" });

        Assert.True(TagValueConverter.TryConvert(new Variant(1), DataType.Int32, kind, out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 1, "name": "Production" }"""), Assert.IsType<JsonObject>(result)));
    }

    [Fact]
    [Trait("Requirement", "SDS-CMP-56")]
    public void Without_a_value_kind_the_data_type_conversion_applies()
    {
        Assert.True(TagValueConverter.TryConvert(new Variant(1), DataType.Int32, null, out var result));

        Assert.Equal(1, result);
    }
}
