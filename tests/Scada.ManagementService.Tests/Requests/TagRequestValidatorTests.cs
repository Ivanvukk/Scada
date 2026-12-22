using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Scada.ManagementService.Requests;
using Scada.ManagementService.Tests.Messaging;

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
    [Trait("Requirement", "FDS-CFG-05.21")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Valid_body_has_no_errors()
    {
        Assert.Empty(Check(ValidBody));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.21")]
    [Trait("Requirement", "FDS-CFG-05.9")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Body_with_only_name_tag_type_data_type_and_address_has_no_errors()
    {
        Assert.Empty(Check("""{ "name": "T1", "tagType": 0, "dataType": 0, "address": "40001" }"""));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.1")]
    [Trait("Requirement", "FDS-CFG-05.9")]
    [Trait("Requirement", "FDS-CFG-05.17")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Every_missing_required_item_is_reported_by_name()
    {
        var errors = Check("""{ "description": "no required items" }""");

        Assert.Equal(["address", "dataType", "name", "tagType"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.All(errors.Values, messages => Assert.Equal([JsonItemChecks.Required], messages));
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.21")]
    [Trait("Requirement", "SDS-CFG-45")]
    [InlineData("name", "1")]
    [InlineData("description", "true")]
    [InlineData("tagType", "\"0\"")]
    [InlineData("dataType", "6.5")]
    [InlineData("address", "40001")]
    [InlineData("rawMin", "\"0\"")]
    [InlineData("rawMax", "true")]
    [InlineData("scaledMin", "{}")]
    [InlineData("scaledMax", "[]")]
    [InlineData("decimalPlaces", "2.5")]
    [InlineData("scanRate", "5000000000")]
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
    [InlineData("dataType", 12)]
    public void Undefined_enumeration_value_is_reported(string item, int value)
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body[item] = value;

        var errors = Check(body.ToJsonString());

        Assert.Equal([item], errors.Keys);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.11")]
    [Trait("Requirement", "SDS-CFG-45")]
    public void Data_type_UInt64_is_accepted()
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body["dataType"] = 11;

        Assert.Empty(Check(body.ToJsonString()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.21")]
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

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.15")]
    [Trait("Requirement", "FDS-CFG-05.21")]
    [Trait("Requirement", "SDS-CFG-73")]
    public void Empty_name_is_reported_on_name()
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body["name"] = "";

        var errors = Check(body.ToJsonString());

        Assert.Equal(["name"], errors.Keys);
        Assert.Equal([JsonItemChecks.NameEmpty], errors["name"]);
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.15")]
    [Trait("Requirement", "SDS-CFG-73")]
    [InlineData(" ")]
    [InlineData("a")]
    public void Name_that_is_not_empty_is_not_trimmed_and_passes(string name)
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body["name"] = name;

        Assert.Empty(Check(body.ToJsonString()));
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.17")]
    [Trait("Requirement", "SDS-CFG-74")]
    [Trait("Requirement", "SDS-CFG-45")]
    [InlineData("name")]
    [InlineData("tagType")]
    [InlineData("dataType")]
    [InlineData("address")]
    public void Required_item_with_null_reports_that_a_value_is_required(string item)
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body[item] = null;

        var errors = Check(body.ToJsonString());

        Assert.Equal([item], errors.Keys);
        Assert.Equal([JsonItemChecks.Required], errors[item]);
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.18")]
    [Trait("Requirement", "SDS-CFG-75")]
    [InlineData("description")]
    [InlineData("dataAccess")]
    [InlineData("engineeringUnit")]
    [InlineData("decimalPlaces")]
    [InlineData("scanRate")]
    [InlineData("deadband")]
    [InlineData("isEnabled")]
    public void Optional_item_with_null_is_accepted(string item)
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body[item] = null;

        var errors = Check(body.ToJsonString());

        Assert.Empty(errors);
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.19")]
    [Trait("Requirement", "FDS-CFG-05.20")]
    [Trait("Requirement", "SDS-CFG-77")]
    [Trait("Requirement", "SDS-CFG-78")]
    [InlineData("A..B")]
    [InlineData(".A")]
    [InlineData("A.")]
    [InlineData(".")]
    public void Name_with_an_empty_part_between_dots_is_reported_on_name_and_logged_as_error(string name)
    {
        var errors = new ConfigurationErrors();
        var logger = new ListLogger<TagRequestValidator>();

        TagRequestValidator.CheckNameParts(name, errors, logger);

        var dictionary = errors.ToDictionary();
        Assert.Equal(["name"], dictionary.Keys);
        Assert.Equal([JsonItemChecks.NameEmptyPart], dictionary["name"]);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains(name, entry.Message, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.19")]
    [Trait("Requirement", "FDS-CFG-05.20")]
    [Trait("Requirement", "SDS-CFG-77")]
    [Trait("Requirement", "SDS-CFG-78")]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("A.B.C")]
    [InlineData(" . ")]
    public void Name_without_an_empty_part_passes_and_logs_nothing(string name)
    {
        var errors = new ConfigurationErrors();
        var logger = new ListLogger<TagRequestValidator>();

        TagRequestValidator.CheckNameParts(name, errors, logger);

        Assert.Empty(errors.ToDictionary());
        Assert.Empty(logger.Entries);
    }
}
