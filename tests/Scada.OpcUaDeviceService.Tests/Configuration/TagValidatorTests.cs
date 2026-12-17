using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;

namespace Scada.OpcUaDeviceService.Tests.Configuration;

public sealed class TagValidatorTests
{
    private static Tag ValidTag() => new() { Id = Guid.NewGuid(), Name = "T", Address = "ns=2;s=Level", ScanRate = 250 };

    public static TheoryData<string, Action<Tag>> InvalidTags() => new()
    {
        { "FDS-OPC-02.9", t => t.ScanRate = 0 },
        { "FDS-OPC-02.9", t => t.ScanRate = -5 },
        { "FDS-OPC-02.10", t => t.Deadband = -0.1 },
        { "FDS-OPC-14.4", t => (t.RawMin, t.RawMax, t.ScaledMin, t.ScaledMax) = (10, 10, 0, 100) },
        { "FDS-OPC-14.5", t => (t.RawMin, t.RawMax) = (0, 10) },
        { "FDS-OPC-14.15", t => t.ScaledMax = 100 }
    };

    [Theory]
    [MemberData(nameof(InvalidTags))]
    [Trait("Requirement", "FDS-OPC-02.9")]
    [Trait("Requirement", "FDS-OPC-02.10")]
    [Trait("Requirement", "FDS-OPC-14.4")]
    [Trait("Requirement", "FDS-OPC-14.5")]
    [Trait("Requirement", "FDS-OPC-14.15")]
    [Trait("Requirement", "SDS-OPC-15")]
    [Trait("Requirement", "SDS-OPC-169")]
    [Trait("Requirement", "SDS-OPC-170")]
    [Trait("Requirement", "SDS-OPC-360")]
    public void Invalid_tag_has_a_reason(string rule, Action<Tag> makeInvalid)
    {
        var tag = ValidTag();
        makeInvalid(tag);

        Assert.False(string.IsNullOrEmpty(TagValidator.Validate(tag)));
        Assert.NotEmpty(rule);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "SDS-OPC-170")]
    [Trait("Requirement", "SDS-OPC-360")]
    public void Tag_with_all_four_range_limits_or_none_is_valid()
    {
        var scaled = ValidTag();
        (scaled.RawMin, scaled.RawMax, scaled.ScaledMin, scaled.ScaledMax) = (0, 10, 0, 100);

        Assert.Null(TagValidator.Validate(scaled));
        Assert.Null(TagValidator.Validate(ValidTag()));
    }
}
