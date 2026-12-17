using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class LinearScalerTests
{
    private static Tag RangeTag(double? rawMin, double? rawMax, double? scaledMin, double? scaledMax)
        => new() { Id = Guid.NewGuid(), RawMin = rawMin, RawMax = rawMax, ScaledMin = scaledMin, ScaledMax = scaledMax };

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "SDS-OPC-92")]
    [InlineData(0.0, 0.0)]
    [InlineData(27648.0, 100.0)]
    [InlineData(13824.0, 50.0)]
    [InlineData(6912.0, 25.0)]
    public void Value_is_scaled_linearly_from_raw_to_scaled_range(double raw, double expected)
    {
        var tag = RangeTag(0, 27648, 0, 100);

        Assert.True(LinearScaler.TryScale(tag, raw, out var scaled));
        Assert.Equal(expected, scaled, precision: 9);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "SDS-OPC-92")]
    public void Division_before_multiplication_keeps_a_large_scaled_range_finite()
    {
        var tag = RangeTag(0, 1000, 0, 1E308);

        Assert.True(LinearScaler.TryScale(tag, 500, out var scaled));
        Assert.Equal(5E307, scaled, 5E297);
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "SDS-OPC-92")]
    [InlineData(4.0, -50.0)]
    [InlineData(20.0, 150.0)]
    [InlineData(12.0, 50.0)]
    public void Value_is_scaled_with_offset_ranges(double raw, double expected)
    {
        var tag = RangeTag(4, 20, -50, 150);

        Assert.True(LinearScaler.TryScale(tag, raw, out var scaled));
        Assert.Equal(expected, scaled, precision: 9);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "SDS-OPC-92")]
    public void Inverted_scaled_range_is_scaled_linearly()
    {
        var tag = RangeTag(0, 10, 100, 0);

        Assert.True(LinearScaler.TryScale(tag, 2.5, out var scaled));
        Assert.Equal(75.0, scaled, precision: 9);
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "SDS-OPC-93")]
    [InlineData(null, null, null, null)]
    [InlineData(0.0, null, null, null)]
    [InlineData(0.0, 10.0, null, null)]
    [InlineData(0.0, 10.0, 0.0, null)]
    [InlineData(null, 10.0, 0.0, 100.0)]
    public void Value_is_not_scaled_unless_all_four_ranges_are_set(double? rawMin, double? rawMax, double? scaledMin, double? scaledMax)
    {
        var tag = RangeTag(rawMin, rawMax, scaledMin, scaledMax);

        Assert.False(LinearScaler.TryScale(tag, 5.0, out var scaled));
        Assert.Equal(5.0, scaled);
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-14.6")]
    [Trait("Requirement", "SDS-OPC-171")]
    [InlineData(-10.0, -100.0)]
    [InlineData(20.0, 200.0)]
    public void Raw_value_outside_raw_range_is_scaled_without_clamping(double raw, double expected)
    {
        var tag = RangeTag(0, 10, 0, 100);

        Assert.True(LinearScaler.TryScale(tag, raw, out var scaled));
        Assert.Equal(expected, scaled, precision: 9);
    }
}
