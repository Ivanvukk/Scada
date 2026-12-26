using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using RabbitMQ.Client;
using Scada.TagService.IntegrationTests.Rig;

namespace Scada.TagService.IntegrationTests.SystemTests;

/// <summary>
/// The MES function actions of the faceplate end to end: automatic run, message, clock, and production release.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class MesActionTests(MessagingFixture broker)
{
    private const string GoodReply = """{ "result": 0, "statusCode": 0, "reason": null, "outputs": [] }""";
    private const string TwoInterfaces = """{"interfaces":[{"name":"IMM_First"},{"name":"IMM_Second"}]}""";
    private const string Imm2Mes = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#";
    private const string GeneralTypes = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#";
    private const string ReleaseAddress =
        $"imm=IMM_First/{Imm2Mes}MachineMESStatus/{GeneralTypes}ProductionControl/{GeneralTypes}ProductionReleasedByMES";

    private static async Task<(Guid DeviceId, FakeDeviceService Device)> ArrangeAsync(TagServiceFactory service, IConnection connection, string? reply)
    {
        var deviceId = service.Management.AddDevice("imm");
        service.Management.SetMachineDescription(deviceId, TwoInterfaces);
        var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = reply;
        return (deviceId, device);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid deviceId, string action, string? body = null) =>
        client.PostAsync($"/api/devices/{deviceId:D}/actions/{action}", body is null ? null : new StringContent(body, Encoding.UTF8, "application/json"));

    private static async Task AssertResultAsync(HttpResponseMessage response, bool accepted, string? reason)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(accepted, result["accepted"]!.GetValue<bool>());
        Assert.Equal(reason, result["reason"]?.GetValue<string>());
    }

    [Theory]
    [InlineData("EnableAutomaticRun", $"{Imm2Mes}MachineMESStatus/{GeneralTypes}ProductionControl", "EnableAutomaticRun")]
    [InlineData("DisableAutomaticRun", $"{Imm2Mes}MachineMESStatus/{GeneralTypes}ProductionControl", "DisableAutomaticRun")]
    [InlineData("ClearMESMessage", $"{Imm2Mes}MachineMESStatus", $"{GeneralTypes}ClearMESMessage")]
    [Trait("Requirement", "FDS-MLD-12.2")]
    [Trait("Requirement", "FDS-MLD-12.3")]
    [Trait("Requirement", "FDS-MLD-13.4")]
    [Trait("Requirement", "SDS-MLD-70")]
    [Trait("Requirement", "SDS-MLD-88")]
    public async Task Action_calls_its_method_without_arguments(string action, string objectPath, string methodName)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, GoodReply);
        await using var _ = device;

        using var response = await PostAsync(client, deviceId, action);

        await AssertResultAsync(response, accepted: true, reason: null);
        var body = Assert.Single(device.Requests).Body;
        Assert.Equal("IMM_First", body["interfaceName"]!.GetValue<string>());
        Assert.Equal(objectPath, body["objectPath"]!.GetValue<string>());
        Assert.Equal(methodName, body["methodName"]!.GetValue<string>());
        Assert.Empty(body["inputs"]!.AsArray());
    }

    [Theory]
    [InlineData("""{"id":"M-1","message":"Check mould","severity":700}""", """["M-1","Check mould",700]""")]
    [InlineData("""{"message":"Check mould","severity":1}""", """["","Check mould",1]""")]
    [Trait("Requirement", "FDS-MLD-13.3")]
    [Trait("Requirement", "SDS-MLD-70")]
    [Trait("Requirement", "SDS-MLD-71")]
    [Trait("Requirement", "SDS-MLD-88")]
    public async Task Message_is_sent_with_id_text_and_severity(string message, string inputs)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, GoodReply);
        await using var _ = device;

        using var response = await PostAsync(client, deviceId, "SetMESMessage", message);

        await AssertResultAsync(response, accepted: true, reason: null);
        var body = Assert.Single(device.Requests).Body;
        Assert.Equal($"{Imm2Mes}MachineMESStatus", body["objectPath"]!.GetValue<string>());
        Assert.Equal($"{GeneralTypes}SetMESMessage", body["methodName"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(inputs), body["inputs"]), body["inputs"]!.ToJsonString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"message":" ","severity":500}""")]
    [InlineData("""{"message":"x","severity":0}""")]
    [InlineData("""{"message":"x","severity":1001}""")]
    [Trait("Requirement", "FDS-MLD-13.2")]
    [Trait("Requirement", "SDS-MLD-71")]
    [Trait("Requirement", "SDS-MLD-88")]
    public async Task Message_without_a_text_or_a_valid_severity_answers_400(string? message)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, GoodReply);
        await using var _ = device;

        using var response = await PostAsync(client, deviceId, "SetMESMessage", message);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(device.Requests);
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-13.5")]
    [Trait("Requirement", "SDS-MLD-70")]
    [Trait("Requirement", "SDS-MLD-72")]
    [Trait("Requirement", "SDS-MLD-88")]
    public async Task Clock_is_set_to_the_time_and_time_zone_of_the_host()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, GoodReply);
        await using var _ = device;
        var before = DateTime.UtcNow;

        using var response = await PostAsync(client, deviceId, "SetMachineTime");

        await AssertResultAsync(response, accepted: true, reason: null);
        var body = Assert.Single(device.Requests).Body;
        Assert.Equal($"{Imm2Mes}MachineConfiguration", body["objectPath"]!.GetValue<string>());
        Assert.Equal($"{GeneralTypes}SetMachineTime", body["methodName"]!.GetValue<string>());
        var inputs = body["inputs"]!.AsArray();
        Assert.Equal(2, inputs.Count);
        var text = inputs[0]!.GetValue<string>();
        Assert.EndsWith("Z", text);
        Assert.InRange(DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind), before, DateTime.UtcNow);
        Assert.Equal((int)TimeZoneInfo.Local.GetUtcOffset(before).TotalMinutes, inputs[1]!["Offset"]!.GetValue<int>());
        Assert.Equal(TimeZoneInfo.Local.IsDaylightSavingTime(before), inputs[1]!["DaylightSavingInOffset"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("ReleaseProduction", true)]
    [InlineData("WithdrawProductionRelease", false)]
    [Trait("Requirement", "FDS-MLD-12.4")]
    [Trait("Requirement", "FDS-MLD-12.5")]
    [Trait("Requirement", "SDS-MLD-73")]
    [Trait("Requirement", "SDS-MLD-74")]
    [Trait("Requirement", "SDS-MLD-75")]
    [Trait("Requirement", "SDS-MLD-77")]
    [Trait("Requirement", "SDS-MLD-88")]
    public async Task Production_release_writes_the_first_tag_on_ProductionReleasedByMES(string action, bool value)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, """{ "result": 0, "statusCode": 0, "reason": null }""");
        await using var _ = device;
        service.Management.AddTag("a other device", address: ReleaseAddress);
        service.Management.AddTag("a other address", deviceId, ReleaseAddress.Replace("IMM_First", "IMM_Second", StringComparison.Ordinal));
        service.Management.AddTag("c", deviceId, ReleaseAddress);
        var tagId = service.Management.AddTag("b", deviceId, ReleaseAddress);

        using var response = await PostAsync(client, deviceId, action);

        await AssertResultAsync(response, accepted: true, reason: null);
        var request = Assert.Single(device.Requests);
        Assert.Equal($"scada.device.{deviceId:D}.write", request.Queue);
        Assert.Equal(["tagId", "value", "requestTimestamp"], request.Body.Select(p => p.Key).ToList());
        Assert.Equal(tagId, request.Body["tagId"]!.GetValue<Guid>());
        Assert.Equal(value, request.Body["value"]!.GetValue<bool>());
        Assert.Equal(DateTimeKind.Utc, request.Body["requestTimestamp"]!.GetValue<DateTime>().Kind);
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-12.6")]
    [Trait("Requirement", "SDS-MLD-76")]
    [Trait("Requirement", "SDS-MLD-88")]
    public async Task Production_release_without_its_tag_is_not_accepted_and_writes_nothing()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, GoodReply);
        await using var _ = device;

        using var response = await PostAsync(client, deviceId, "ReleaseProduction");

        await AssertResultAsync(response, accepted: false, "No tag for ProductionReleasedByMES");
        Assert.Empty(device.Requests);
    }

    [Theory]
    [InlineData("""{ "result": 0, "statusCode": 2151350272, "reason": null }""", "Bad status 0x803B0000")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 2 }""", "Rejected: InputTag")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 8 }""", "Rejected: Timeout")]
    [InlineData("""{ "result": 2, "statusCode": null, "reason": null }""", "Outcome unknown")]
    [Trait("Requirement", "FDS-MLD-12.7")]
    [Trait("Requirement", "SDS-MLD-73")]
    [Trait("Requirement", "SDS-MLD-77")]
    [Trait("Requirement", "SDS-MLD-88")]
    public async Task Failed_write_answers_not_accepted_with_its_reason(string reply, string reason)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, reply);
        await using var _ = device;
        service.Management.AddTag("release", deviceId, ReleaseAddress);

        using var response = await PostAsync(client, deviceId, "ReleaseProduction");

        await AssertResultAsync(response, accepted: false, reason);
    }
}
