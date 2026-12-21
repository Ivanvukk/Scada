using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class EnumerationConverterTests
{
    private static EnumDefinition Definition() => new()
    {
        Fields = new[]
        {
            new EnumField { Value = 0, Name = "Off" },
            new EnumField { Value = 2, Name = "Running" }
        }
    };

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.4")]
    [Trait("Requirement", "SDS-EMAP-34")]
    public void Names_are_taken_from_the_enum_definition_of_the_data_type()
    {
        var names = EnumerationConverter.Names(Definition());

        Assert.Equal(new Dictionary<long, string> { [0] = "Off", [2] = "Running" }, names);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.4")]
    [Trait("Requirement", "FDS-EMAP-04.12")]
    [Trait("Requirement", "SDS-EMAP-35")]
    public void Enumeration_value_is_published_as_a_json_object_with_value_and_name()
    {
        Assert.True(EnumerationConverter.TryConvert(2, EnumerationConverter.Names(Definition()), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 2, "name": "Running" }"""), Assert.IsType<JsonObject>(result)));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.12")]
    [Trait("Requirement", "SDS-EMAP-35")]
    public void Enumeration_value_without_a_defined_name_has_a_null_name()
    {
        Assert.True(EnumerationConverter.TryConvert(7, EnumerationConverter.Names(Definition()), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 7, "name": null }"""), Assert.IsType<JsonObject>(result)));
    }

    [Fact]
    [Trait("Requirement", "SDS-EMAP-35")]
    public void Non_integer_enumeration_value_is_a_conversion_failure()
    {
        Assert.False(EnumerationConverter.TryConvert("Running", EnumerationConverter.Names(Definition()), out var result));
        Assert.Null(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [Trait("Requirement", "FDS-EMAP-04.12")]
    [Trait("Requirement", "SDS-EMAP-35")]
    public void Enumeration_field_without_a_name_is_published_with_a_null_name(string? fieldName)
    {
        var definition = new EnumDefinition { Fields = new[] { new EnumField { Value = 5, Name = fieldName! } } };

        Assert.True(EnumerationConverter.TryConvert(5, EnumerationConverter.Names(definition), out var result));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "value": 5, "name": null }"""), Assert.IsType<JsonObject>(result)));
    }
}
