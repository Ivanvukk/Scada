using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Scada.TagService.IntegrationTests.Rig;

namespace Scada.TagService.IntegrationTests.SystemTests;

/// <summary>
/// The E77 devices, their Machine descriptions, and the device and address of each tag, read from the ManagementService.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DeviceDataTests(MessagingFixture broker)
{
    private const string Devices = "/api/devices";

    private static string MachineDescriptionUrl(Guid deviceId) => $"{Devices}/{deviceId:D}/machine-description";

    [Fact]
    [Trait("Requirement", "FDS-MLD-02.1")]
    [Trait("Requirement", "SDS-MLD-01")]
    [Trait("Requirement", "SDS-MLD-04")]
    [Trait("Requirement", "SDS-MLD-05")]
    [Trait("Requirement", "SDS-MLD-49")]
    public async Task Device_list_returns_id_and_name_of_each_E77_device_ordered_by_name()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        var lower = service.Management.AddDevice("b_imm");
        var upper = service.Management.AddDevice("B_imm", """{"interfaceProfile":"EUROMAP77"}""");
        var first = service.Management.AddDevice("a_imm", """{"interfaceProfile":"euromap77"}""");
        service.Management.AddDevice("no_profile", """{"endpointUrl":"opc.tcp://plc.example:4840"}""");
        service.Management.AddDevice("none_profile", """{"interfaceProfile":"None"}""");
        service.Management.AddDevice("number_profile", """{"interfaceProfile":1}""");
        service.Management.AddDevice("array_settings", """["Euromap77"]""");
        service.Management.AddDevice("not_json", "not json");

        using var response = await client.GetAsync(Devices);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var devices = (await response.Content.ReadFromJsonAsync<JsonArray>())!;
        Assert.All(devices, d => Assert.Equal(["id", "name"], d!.AsObject().Select(p => p.Key).ToList()));
        Assert.Equal(["B_imm", "a_imm", "b_imm"], devices.Select(d => d!["name"]!.GetValue<string>()).ToList());
        Assert.Equal([upper, first, lower], devices.Select(d => Guid.Parse(d!["id"]!.GetValue<string>())).ToList());
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-02.2")]
    [Trait("Requirement", "SDS-MLD-02")]
    [Trait("Requirement", "SDS-MLD-06")]
    [Trait("Requirement", "SDS-MLD-49")]
    public async Task Machine_description_returns_its_content()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        var deviceId = service.Management.AddDevice("imm");
        const string content = """{"deviceId":"x","interfaces":[{"name":"IMM_Example","identification":{"manufacturer":"ACME"}}],"variables":[]}""";
        service.Management.SetMachineDescription(deviceId, content);

        using var response = await client.GetAsync(MachineDescriptionUrl(deviceId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(content), await response.Content.ReadFromJsonAsync<JsonNode>()));
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-02.2")]
    [Trait("Requirement", "FDS-MLD-03.2")]
    [Trait("Requirement", "SDS-MLD-02")]
    [Trait("Requirement", "SDS-MLD-06")]
    [Trait("Requirement", "SDS-MLD-49")]
    public async Task Device_without_a_Machine_description_answers_404()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        var deviceId = service.Management.AddDevice("imm");

        using var response = await client.GetAsync(MachineDescriptionUrl(deviceId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(null, Devices)]
    [InlineData(HttpStatusCode.NoContent, Devices)]
    [InlineData(HttpStatusCode.ServiceUnavailable, Devices)]
    [InlineData(null, "machine-description")]
    [InlineData(HttpStatusCode.NoContent, "machine-description")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "machine-description")]
    [Trait("Requirement", "FDS-MLD-02.1")]
    [Trait("Requirement", "FDS-MLD-02.2")]
    [Trait("Requirement", "FDS-MLD-09.2")]
    [Trait("Requirement", "SDS-MLD-03")]
    [Trait("Requirement", "SDS-MLD-49")]
    public async Task ManagementService_unreachable_or_other_answer_than_200_answers_500(HttpStatusCode? status, string endpoint)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        var deviceId = service.Management.AddDevice("imm");
        service.Management.SetMachineDescription(deviceId, """{"interfaces":[]}""");
        service.Management.Unreachable = status is null;
        service.Management.FailWith = status;

        using var response = await client.GetAsync(endpoint == Devices ? Devices : MachineDescriptionUrl(deviceId));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-05.1")]
    [Trait("Requirement", "FDS-MLD-05.8")]
    [Trait("Requirement", "SDS-MLD-07")]
    [Trait("Requirement", "SDS-MLD-08")]
    [Trait("Requirement", "SDS-MLD-49")]
    public async Task Tag_list_answers_deviceId_and_address_of_each_tag_ordered_by_name()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        var deviceId = Guid.NewGuid();
        var second = service.Management.AddTag("b_cycles", deviceId, "ns=2;s=Cycles");
        var first = service.Management.AddTag("a_status", deviceId, "ns=2;s=Status");

        var tags = (await client.GetFromJsonAsync<JsonArray>(TagApi.Tags))!;

        Assert.Equal([first, second], tags.Select(t => Guid.Parse(t!["id"]!.GetValue<string>())).ToList());
        Assert.All(tags, t => Assert.Equal(deviceId, Guid.Parse(t!["deviceId"]!.GetValue<string>())));
        Assert.Equal(["ns=2;s=Status", "ns=2;s=Cycles"], tags.Select(t => t!["address"]!.GetValue<string>()).ToList());
    }
}
