using System.Text.Json;
using Opc.Ua;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Writing;

namespace Scada.OpcUaDeviceService.Tests.Writing;

public sealed class WriteValueConverterTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static object? Convert(string json, BuiltInType type)
    {
        Assert.Null(WriteValueConverter.TryConvert(Json(json), type, out var value));
        return value.AsBoxedObject();
    }

    public static TheoryData<string, BuiltInType, object> Conversions() => new()
    {
        { "true", BuiltInType.Boolean, true },
        { "\"False\"", BuiltInType.Boolean, false },
        { "-100", BuiltInType.SByte, (sbyte)-100 },
        { "200", BuiltInType.Byte, (byte)200 },
        { "-30000", BuiltInType.Int16, (short)-30000 },
        { "60000", BuiltInType.UInt16, (ushort)60000 },
        { "-2000000000", BuiltInType.Int32, -2000000000 },
        { "4000000000", BuiltInType.UInt32, 4000000000u },
        { "-9000000000000000000", BuiltInType.Int64, -9000000000000000000L },
        { "9000000000000000000", BuiltInType.UInt64, 9000000000000000000ul },
        { "1.5", BuiltInType.Float, 1.5f },
        { "2.25", BuiltInType.Double, 2.25 },
        { "\"2.25\"", BuiltInType.Double, 2.25 },
        { "\"written\"", BuiltInType.String, "written" },
        { "42", BuiltInType.String, "42" }
    };

    [Theory]
    [MemberData(nameof(Conversions))]
    [Trait("Requirement", "FDS-OPC-16.3")]
    [Trait("Requirement", "SDS-OPC-115")]
    public void Value_is_converted_to_the_server_data_type(string json, BuiltInType type, object expected)
    {
        Assert.Equal(expected, Convert(json, type));
    }

    [Theory]
    [InlineData("2.5", 3)]
    [InlineData("-2.5", -3)]
    [InlineData("3.5", 4)]
    [InlineData("2.4", 2)]
    [InlineData("\"2.5\"", 3)]
    [InlineData("\"-2.5\"", -3)]
    [Trait("Requirement", "FDS-OPC-16.20")]
    [Trait("Requirement", "FDS-OPC-16.3")]
    [Trait("Requirement", "SDS-OPC-222")]
    public void Integer_server_type_rounds_half_away_from_zero(string json, int expected)
    {
        Assert.Equal(expected, Convert(json, BuiltInType.Int32));
    }

    [Theory]
    [InlineData("\"abc\"", BuiltInType.Int32)]
    [InlineData("\"abc\"", BuiltInType.Double)]
    [InlineData("\"yes\"", BuiltInType.Boolean)]
    [InlineData("null", BuiltInType.Int32)]
    [InlineData("[1, 2]", BuiltInType.Int32)]
    [InlineData("{\"a\": 1}", BuiltInType.String)]
    [InlineData("1", BuiltInType.DateTime)]
    [Trait("Requirement", "FDS-OPC-16.8")]
    [Trait("Requirement", "SDS-OPC-116")]
    public void Value_that_cannot_be_converted_is_a_conversion_failure(string json, BuiltInType type)
    {
        Assert.Equal(WriteRejectReason.ConversionFailed, WriteValueConverter.TryConvert(Json(json), type, out _));
    }

    [Theory]
    [InlineData("70000", BuiltInType.Int16)]
    [InlineData("-1", BuiltInType.UInt32)]
    [InlineData("256", BuiltInType.Byte)]
    [InlineData("127.5", BuiltInType.SByte)]
    [InlineData("\"99999999999999999999\"", BuiltInType.Int64)]
    [InlineData("1e300", BuiltInType.Int64)]
    [InlineData("1e300", BuiltInType.Float)]
    [Trait("Requirement", "FDS-OPC-16.14")]
    [Trait("Requirement", "SDS-OPC-220")]
    public void Value_outside_the_server_type_range_is_out_of_range(string json, BuiltInType type)
    {
        Assert.Equal(WriteRejectReason.OutOfRange, WriteValueConverter.TryConvert(Json(json), type, out _));
    }
}
