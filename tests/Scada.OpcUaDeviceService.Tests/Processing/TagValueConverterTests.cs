using System.Globalization;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Processing;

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

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.11")]
    [Trait("Requirement", "FDS-OPC-14.2")]
    [Trait("Requirement", "SDS-OPC-89")]
    public void Arrays_are_conversion_failures()
    {
        var array = new Variant(new ArrayOf<double>(new[] { 1.0, 2.0 }));

        Assert.False(TagValueConverter.TryConvert(array, DataType.Double, out var result));
        Assert.Null(result);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.12")]
    [Trait("Requirement", "FDS-OPC-14.2")]
    [Trait("Requirement", "SDS-OPC-89")]
    public void Extension_objects_are_conversion_failures()
    {
        Assert.False(TagValueConverter.TryConvert(new Variant(new ExtensionObject()), DataType.String, out var result));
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
}
