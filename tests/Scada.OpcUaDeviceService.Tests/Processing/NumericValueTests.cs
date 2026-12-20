using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class NumericValueTests
{
    public static TheoryData<object> Numbers() => new()
    {
        (sbyte)3, (byte)3, (short)3, (ushort)3, 3, 3u, 3L, 3UL, 3f, 3.0, 3m
    };

    [Theory]
    [MemberData(nameof(Numbers))]
    [Trait("Requirement", "FDS-OPC-13.2")]
    [Trait("Requirement", "SDS-OPC-365")]
    public void Clr_numeric_types_read_as_double(object value)
    {
        Assert.True(NumericValue.TryToDouble(value, out var result));
        Assert.Equal(3.0, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("3")]
    [InlineData(true)]
    [Trait("Requirement", "FDS-OPC-13.5")]
    [Trait("Requirement", "SDS-OPC-85")]
    [Trait("Requirement", "SDS-OPC-365")]
    public void Other_types_are_not_numeric(object? value)
    {
        Assert.False(NumericValue.TryToDouble(value, out _));
    }
}
