using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class OptionSetConverterTests
{
    private static ArrayOf<LocalizedText> OptionSetValues() => new[]
    {
        new LocalizedText("en", "Heating"),
        new LocalizedText("en", ""),
        new LocalizedText("en", "Cooling"),
        new LocalizedText("en", "Alarm")
    };

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "SDS-EMAP-128")]
    [Trait("Requirement", "SDS-EMAP-129")]
    public void Bit_mask_is_published_with_the_names_of_the_set_bits()
    {
        Assert.True(OptionSetConverter.TryConvert((ushort)0b1101, OptionSetConverter.Names(OptionSetValues()), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 13, "names": ["Heating", "Cooling", "Alarm"] }"""), Assert.IsType<JsonObject>(result)));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "SDS-EMAP-128")]
    [Trait("Requirement", "SDS-EMAP-129")]
    public void Set_bit_without_a_name_adds_no_name()
    {
        Assert.True(OptionSetConverter.TryConvert(0b0010u, OptionSetConverter.Names(OptionSetValues()), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 2, "names": [] }"""), Assert.IsType<JsonObject>(result)));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "SDS-EMAP-130")]
    public void Signed_or_non_integer_bit_mask_is_a_conversion_failure()
    {
        Assert.False(OptionSetConverter.TryConvert(-1, OptionSetConverter.Names(OptionSetValues()), out var result));
        Assert.Null(result);
        Assert.False(OptionSetConverter.TryConvert(1.0, OptionSetConverter.Names(OptionSetValues()), out _));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "SDS-EMAP-130")]
    public void OptionSet_structure_value_is_a_conversion_failure()
    {
        var structure = new ExtensionObject(new OptionSet { Value = (ByteString)new byte[] { 1 }, ValidBits = (ByteString)new byte[] { 1 } }, false);

        Assert.False(OptionSetConverter.TryConvert(structure, OptionSetConverter.Names(OptionSetValues()), out var result));
        Assert.Null(result);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.5")]
    [Trait("Requirement", "SDS-EMAP-133")]
    public void OptionSet_data_type_names_come_from_its_enum_definition_by_bit_position()
    {
        var definition = new EnumDefinition
        {
            IsOptionSet = true,
            Fields = new[] { new EnumField { Value = 0, Name = "Heating" }, new EnumField { Value = 3, Name = "Alarm" }, new EnumField { Value = 5, Name = "" } }
        };

        Assert.True(OptionSetConverter.TryConvert(0b101001u, OptionSetConverter.Names(definition), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 41, "names": ["Heating", "Alarm"] }"""), Assert.IsType<JsonObject>(result)));
    }
}
