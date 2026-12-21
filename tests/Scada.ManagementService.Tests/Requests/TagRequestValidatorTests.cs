using System.Text.Json.Nodes;
using Scada.ManagementService.Requests;

namespace Scada.ManagementService.Tests.Requests;

public sealed class TagRequestValidatorTests
{
    private const string ValidBody = """
        { "name": "TANK_01_LEVEL", "description": "Level", "tagType": 0, "dataAccess": 2, "dataType": 6, "address": "ns=2;s=Level",
          "engineeringUnit": "m", "rawMin": 0, "rawMax": 4095, "scaledMin": null, "scaledMax": 10.5, "decimalPlaces": 2,
          "scanRate": 1000, "deadband": 0.5, "isEnabled": true }
        """;

    private static Dictionary<string, string[]> Check(string json)
    {
        var errors = new ConfigurationErrors();
        TagRequestValidator.CheckItems(JsonNode.Parse(json)!.AsObject(), errors);
        return errors.ToDictionary();
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.5")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Valid_body_has_no_errors()
    {
        Assert.Empty(Check(ValidBody));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.5")]
    [Trait("Requirement", "FDS-CFG-05.9")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Body_with_only_name_tag_type_data_type_and_address_has_no_errors()
    {
        Assert.Empty(Check("""{ "name": "T1", "tagType": 0, "dataType": 0, "address": "40001" }"""));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.1")]
    [Trait("Requirement", "FDS-CFG-05.9")]
    [Trait("Requirement", "FDS-CFG-05.10")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Every_missing_required_item_is_reported_by_name()
    {
        var errors = Check("""{ "description": "no required items" }""");

        Assert.Equal(["address", "dataType", "name", "tagType"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.All(errors.Values, messages => Assert.Equal([DeviceRequestValidator.Required], messages));
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.5")]
    [Trait("Requirement", "SDS-CFG-45")]
    [InlineData("name", "1")]
    [InlineData("name", "null")]
    [InlineData("description", "true")]
    [InlineData("tagType", "\"0\"")]
    [InlineData("dataAccess", "null")]
    [InlineData("dataType", "6.5")]
    [InlineData("address", "40001")]
    [InlineData("engineeringUnit", "null")]
    [InlineData("rawMin", "\"0\"")]
    [InlineData("rawMax", "true")]
    [InlineData("scaledMin", "{}")]
    [InlineData("scaledMax", "[]")]
    [InlineData("decimalPlaces", "2.5")]
    [InlineData("scanRate", "5000000000")]
    [InlineData("deadband", "null")]
    [InlineData("deadband", "\"0.5\"")]
    [InlineData("isEnabled", "1")]
    public void Item_with_wrong_json_type_is_reported_on_that_item(string item, string value)
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body[item] = JsonNode.Parse(value);

        var errors = Check(body.ToJsonString());

        Assert.Equal([item], errors.Keys);
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.11")]
    [Trait("Requirement", "SDS-CFG-45")]
    [InlineData("tagType", 4)]
    [InlineData("tagType", -1)]
    [InlineData("dataAccess", 3)]
    [InlineData("dataType", 9)]
    public void Undefined_enumeration_value_is_reported(string item, int value)
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body[item] = value;

        var errors = Check(body.ToJsonString());

        Assert.Equal([item], errors.Keys);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.5")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Null_ranges_and_unknown_items_are_accepted()
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body["rawMin"] = null;
        body["rawMax"] = null;
        body["scaledMax"] = null;
        body["id"] = "ignored";
        body["currentValue"] = 1;

        Assert.Empty(Check(body.ToJsonString()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.1")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Errors_in_several_items_are_all_reported()
    {
        var errors = Check("""{ "name": 1, "tagType": 9, "dataType": 0, "scanRate": "x" }""");

        Assert.Equal(["address", "name", "scanRate", "tagType"], errors.Keys.Order(StringComparer.Ordinal));
    }
}
