using System.Text.Json.Nodes;
using Scada.ManagementService.Requests;

namespace Scada.ManagementService.Tests.Requests;

public sealed class DeviceRequestValidatorTests
{
    private const string ValidBody = """
        { "name": "PLC_01", "description": "Line 1", "deviceType": 1, "isEnabled": true, "reconnectPeriod": 5000,
          "authentication": 0, "credentialId": null, "settings": "{}" }
        """;

    private static Dictionary<string, string[]> Check(string json)
    {
        var errors = new ConfigurationErrors();
        DeviceRequestValidator.CheckItems(JsonNode.Parse(json)!.AsObject(), errors);
        return errors.ToDictionary();
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.5")]
    [Trait("Requirement", "SDS-CFG-24")]
    public void Valid_body_has_no_errors()
    {
        Assert.Empty(Check(ValidBody));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.5")]
    [Trait("Requirement", "FDS-CFG-05.8")]
    [Trait("Requirement", "SDS-CFG-24")]
    public void Body_with_only_name_device_type_and_settings_has_no_errors()
    {
        Assert.Empty(Check("""{ "name": "PLC_01", "deviceType": 0, "settings": "{}" }"""));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.1")]
    [Trait("Requirement", "FDS-CFG-05.3")]
    [Trait("Requirement", "FDS-CFG-05.8")]
    [Trait("Requirement", "FDS-CFG-05.10")]
    [Trait("Requirement", "SDS-CFG-23")]
    [Trait("Requirement", "SDS-CFG-24")]
    public void Every_missing_required_item_is_reported_by_name()
    {
        var errors = Check("""{ "description": "no required items" }""");

        Assert.Equal(["deviceType", "name", "settings"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.All(errors.Values, messages => Assert.Equal([DeviceRequestValidator.Required], messages));
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.3")]
    [Trait("Requirement", "FDS-CFG-05.5")]
    [Trait("Requirement", "SDS-CFG-24")]
    [InlineData("name", "1")]
    [InlineData("name", "null")]
    [InlineData("description", "true")]
    [InlineData("deviceType", "\"1\"")]
    [InlineData("deviceType", "1.5")]
    [InlineData("isEnabled", "\"true\"")]
    [InlineData("isEnabled", "1")]
    [InlineData("reconnectPeriod", "\"5000\"")]
    [InlineData("reconnectPeriod", "5000000000")]
    [InlineData("authentication", "null")]
    [InlineData("credentialId", "\"not-a-guid\"")]
    [InlineData("credentialId", "42")]
    [InlineData("settings", "{}")]
    public void Item_with_wrong_json_type_is_reported_on_that_item(string item, string value)
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body[item] = JsonNode.Parse(value);

        var errors = Check(body.ToJsonString());

        Assert.Equal([item], errors.Keys);
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.11")]
    [Trait("Requirement", "SDS-CFG-24")]
    [InlineData("deviceType", 3)]
    [InlineData("deviceType", -1)]
    [InlineData("authentication", 3)]
    public void Undefined_enumeration_value_is_reported(string item, int value)
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body[item] = value;

        var errors = Check(body.ToJsonString());

        Assert.Equal([item], errors.Keys);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.5")]
    [Trait("Requirement", "SDS-CFG-24")]
    public void Credential_id_as_guid_string_and_unknown_items_are_accepted()
    {
        var body = JsonNode.Parse(ValidBody)!.AsObject();
        body["credentialId"] = Guid.NewGuid().ToString();
        body["id"] = "ignored";
        body["somethingElse"] = 1;

        Assert.Empty(Check(body.ToJsonString()));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.1")]
    [Trait("Requirement", "SDS-CFG-23")]
    [Trait("Requirement", "SDS-CFG-24")]
    public void Errors_in_several_items_are_all_reported()
    {
        var errors = Check("""{ "name": 1, "deviceType": 9, "reconnectPeriod": "x" }""");

        Assert.Equal(["deviceType", "name", "reconnectPeriod", "settings"], errors.Keys.Order(StringComparer.Ordinal));
    }
}
