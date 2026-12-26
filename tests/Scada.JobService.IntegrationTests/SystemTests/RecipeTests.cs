using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Scada.JobService.IntegrationTests.Rig;

namespace Scada.JobService.IntegrationTests.SystemTests;

/// <summary>
/// Reading the recipes of a device end to end: the recipes endpoint, the GetProductionDatasetList call on the broker, and a fake device service.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RecipeTests(MessagingFixture rig)
{
    private const string Euromap77Settings = """{"endpointUrl":"opc.tcp://plc.example:4840","interfaceProfile":"Euromap77"}""";

    // Time to watch for a call that must not arrive. A call is published before the recipes endpoint answers.
    private static readonly TimeSpan NoCallPeriod = TimeSpan.FromMilliseconds(500);

    private static async Task<HttpResponseMessage> GetRecipesAsync(HttpClient client, Guid deviceId) =>
        await client.GetAsync($"/api/devices/{deviceId}/recipes");

    /// <summary>Reads the recipes of a EUROMAP 77 device whose fake device service answers <paramref name="reply"/>.</summary>
    private async Task<(HttpStatusCode Status, JsonArray? Body, FakeDeviceService.Request Request)> ReadWithReplyAsync(string? reply)
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var deviceId = service.Management.AddDevice(Euromap77Settings);
        service.Management.SetMachineDescription(deviceId, FakeManagementService.DiscoveryResult(deviceId, "IMM_Recipes"));
        await using var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = reply;

        using var response = await GetRecipesAsync(client, deviceId);

        var body = response.StatusCode == HttpStatusCode.OK ? await response.Content.ReadFromJsonAsync<JsonArray>() : null;
        return (response.StatusCode, body, Assert.Single(device.Requests));
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-12.1")]
    [Trait("Requirement", "FDS-JOB-12.2")]
    [Trait("Requirement", "FDS-JOB-12.3")]
    [Trait("Requirement", "SDS-JOB-131")]
    [Trait("Requirement", "SDS-JOB-145")]
    [Trait("Requirement", "SDS-JOB-146")]
    [Trait("Requirement", "SDS-JOB-147")]
    [Trait("Requirement", "SDS-JOB-160")]
    public async Task Recipes_are_the_names_and_descriptions_of_GetProductionDatasetList()
    {
        const string reply = """
            { "result": 0, "statusCode": 0, "reason": null, "outputs": [[
              { "Name": "DS-4711", "Description": "Housing black", "MouldId": "M-0815", "Size": 2048 },
              { "Name": "DS-4712", "Description": "", "MouldId": "", "Size": 0 }
            ]] }
            """;

        var (status, body, request) = await ReadWithReplyAsync(reply);

        Assert.Equal("IMM_Recipes", request.Body["interfaceName"]!.GetValue<string>());
        Assert.Equal("http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#ProductionDatasetManagement/http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#ProductionDatasetLists", request.Body["objectPath"]!.GetValue<string>());
        Assert.Equal("GetProductionDatasetList", request.Body["methodName"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(new JsonArray("", ""), request.Body["inputs"]), $"inputs were {request.Body["inputs"]!.ToJsonString()}");
        Assert.Equal(HttpStatusCode.OK, status);
        var expected = new JsonArray(
            new JsonObject { ["name"] = "DS-4711", ["description"] = "Housing black" },
            new JsonObject { ["name"] = "DS-4712", ["description"] = "" });
        Assert.True(JsonNode.DeepEquals(expected, body), $"body was {body!.ToJsonString()}");
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-12.7")]
    [Trait("Requirement", "SDS-JOB-131")]
    [Trait("Requirement", "SDS-JOB-146")]
    [Trait("Requirement", "SDS-JOB-148")]
    [Trait("Requirement", "SDS-JOB-160")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 2, "outputs": null }""")]
    [InlineData("""{ "result": 2, "statusCode": null, "reason": null, "outputs": null }""")]
    [InlineData("""{ "result": 0, "statusCode": 2150891520, "reason": null, "outputs": [] }""")]
    [InlineData("""{ "result": 0, "statusCode": 0, "reason": null, "outputs": [] }""")]
    [InlineData("""{ "result": 0, "statusCode": 0, "reason": null, "outputs": [null] }""")]
    public async Task Recipes_answer_502_for_a_reply_without_a_good_output(string reply)
    {
        var (status, _, _) = await ReadWithReplyAsync(reply);

        Assert.Equal(HttpStatusCode.BadGateway, status);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-12.7")]
    [Trait("Requirement", "SDS-JOB-131")]
    [Trait("Requirement", "SDS-JOB-148")]
    [Trait("Requirement", "SDS-JOB-160")]
    public async Task Recipes_answer_502_when_the_device_does_not_reply()
    {
        var (status, _, _) = await ReadWithReplyAsync(reply: null);

        Assert.Equal(HttpStatusCode.BadGateway, status);
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-12.7")]
    [Trait("Requirement", "SDS-JOB-131")]
    [Trait("Requirement", "SDS-JOB-146")]
    [Trait("Requirement", "SDS-JOB-160")]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Recipes_answer_502_and_make_no_call_when_a_device_check_fails(bool euromap77, bool machineDescription)
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var deviceId = euromap77 ? service.Management.AddDevice(Euromap77Settings) : service.Management.AddDevice();
        if (machineDescription)
        {
            service.Management.SetMachineDescription(deviceId, FakeManagementService.DiscoveryResult(deviceId));
        }

        await using var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = """{ "result": 0, "statusCode": 0, "reason": null, "outputs": [[]] }""";

        using var response = await GetRecipesAsync(client, deviceId);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        await Eventually.NeverAsync(() => !device.Requests.IsEmpty, NoCallPeriod, () => "a method call arrived at the device");
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-12.7")]
    [Trait("Requirement", "SDS-JOB-146")]
    [Trait("Requirement", "SDS-JOB-160")]
    public async Task Recipes_of_an_unknown_device_answer_502()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();

        using var response = await GetRecipesAsync(client, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }
}
