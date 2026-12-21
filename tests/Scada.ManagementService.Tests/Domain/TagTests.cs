using System.Text.Json;
using Scada.Domain.Tags;

namespace Scada.ManagementService.Tests.Domain;

public sealed class TagTests
{
    [Fact]
    [Trait("Requirement", "FDS-CFG-02.17")]
    [Trait("Requirement", "SDS-CFG-58")]
    public void A_new_tag_has_no_device()
    {
        Assert.Null(new Tag().DeviceId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.19")]
    [Trait("Requirement", "SDS-CFG-58")]
    public void An_explicit_null_device_id_parses_into_a_tag_without_a_device()
    {
        var tag = JsonSerializer.Deserialize<Tag>("""{ "name": "T1", "deviceId": null }""", new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Null(tag!.DeviceId);
    }
}
