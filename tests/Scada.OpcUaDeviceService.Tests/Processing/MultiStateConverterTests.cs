using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class MultiStateConverterTests
{
    private static ArrayOf<EnumValueType> EnumValues() => new[]
    {
        new EnumValueType { Value = 1, DisplayName = new LocalizedText("en", "Automatic") },
        new EnumValueType { Value = 4, DisplayName = new LocalizedText("en", "Manual") }
    };

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.6")]
    [Trait("Requirement", "SDS-EMAP-131")]
    [Trait("Requirement", "SDS-EMAP-132")]
    public void Multi_state_value_is_published_with_the_name_of_the_matching_enum_value()
    {
        Assert.True(MultiStateConverter.TryConvert((uint)4, MultiStateConverter.Names(EnumValues()), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 4, "name": "Manual" }"""), Assert.IsType<JsonObject>(result)));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.6")]
    [Trait("Requirement", "SDS-EMAP-131")]
    [Trait("Requirement", "SDS-EMAP-132")]
    public void Multi_state_value_without_a_matching_enum_value_has_a_null_name()
    {
        Assert.True(MultiStateConverter.TryConvert(2, MultiStateConverter.Names(EnumValues()), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 2, "name": null }"""), Assert.IsType<JsonObject>(result)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [Trait("Requirement", "FDS-EMAP-04.6")]
    [Trait("Requirement", "FDS-EMAP-04.12")]
    [Trait("Requirement", "SDS-EMAP-132")]
    public void Enum_value_without_a_display_name_text_is_published_with_a_null_name(string? text)
    {
        ArrayOf<EnumValueType> enumValues = new[] { new EnumValueType { Value = 3, DisplayName = new LocalizedText("en", text!) } };

        Assert.True(MultiStateConverter.TryConvert(3, MultiStateConverter.Names(enumValues), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 3, "name": null }"""), Assert.IsType<JsonObject>(result)));
    }
}
