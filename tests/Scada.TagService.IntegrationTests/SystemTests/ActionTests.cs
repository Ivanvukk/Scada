using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using RabbitMQ.Client;
using Scada.TagService.IntegrationTests.Rig;

namespace Scada.TagService.IntegrationTests.SystemTests;

/// <summary>
/// Faceplate actions end to end: the action endpoint, the method call on the broker, a fake device service, and the action result.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ActionTests(MessagingFixture broker)
{
    private const string GoodReply = """{ "result": 0, "statusCode": 0, "reason": null, "outputs": [] }""";
    private const string TwoInterfaces = """{"interfaces":[{"name":"IMM_First"},{"name":"IMM_Second"}]}""";

    // Port 1 on the loopback address refuses the connection at once.
    private static readonly Uri UnreachableBroker = new("amqp://127.0.0.1:1/");

    // Time to watch for a call that must not arrive. A call is published before the action endpoint answers.
    private static readonly TimeSpan NoCallPeriod = TimeSpan.FromMilliseconds(500);

    private static string ActionUrl(Guid deviceId, string action) => $"/api/devices/{deviceId:D}/actions/{action}";

    /// <summary>A EUROMAP 77 device with a Machine description of <paramref name="content"/>, and its fake device service.</summary>
    private static async Task<(Guid DeviceId, FakeDeviceService Device)> ArrangeAsync(TagServiceFactory service, IConnection connection, string? content)
    {
        var deviceId = service.Management.AddDevice("imm");
        if (content is not null)
        {
            service.Management.SetMachineDescription(deviceId, content);
        }

        return (deviceId, await FakeDeviceService.StartAsync(connection, deviceId));
    }

    private static async Task<JsonObject> PostActionAsync(HttpClient client, Guid deviceId, string action)
    {
        using var response = await client.PostAsync(ActionUrl(deviceId, action), content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static void AssertResult(JsonObject result, bool accepted, string? reason)
    {
        Assert.Equal(["accepted", "reason"], result.Select(p => p.Key).ToList());
        Assert.Equal(accepted, result["accepted"]!.GetValue<bool>());
        Assert.Equal(reason, result["reason"]?.GetValue<string>());
    }

    private static Task AssertNoCallAsync(FakeDeviceService device) =>
        Eventually.NeverAsync(() => !device.Requests.IsEmpty, NoCallPeriod, () => "a method call arrived at the device");

    /// <summary>Posts StartJob to a device whose fake device service answers <paramref name="reply"/>, and returns the result and the time it took.</summary>
    private async Task<(JsonObject Result, TimeSpan Time)> CallWithReplyAsync(string? reply)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, TwoInterfaces);
        await using var _ = device;
        device.Reply = reply;

        var watch = Stopwatch.StartNew();
        var result = await PostActionAsync(client, deviceId, "StartJob");
        return (result, watch.Elapsed);
    }

    [Theory]
    [InlineData("StartJob")]
    [InlineData("InterruptJob")]
    [InlineData("FinishJob")]
    [InlineData("StopAtCycleEnd")]
    [InlineData("ResetJobCounters")]
    [Trait("Requirement", "FDS-MLD-07.2")]
    [Trait("Requirement", "FDS-MLD-07.3")]
    [Trait("Requirement", "FDS-MLD-07.4")]
    [Trait("Requirement", "FDS-MLD-07.5")]
    [Trait("Requirement", "FDS-MLD-07.6")]
    [Trait("Requirement", "FDS-MLD-07.8")]
    [Trait("Requirement", "FDS-MLD-03.3")]
    [Trait("Requirement", "FDS-MLD-08.1")]
    [Trait("Requirement", "SDS-MLD-10")]
    [Trait("Requirement", "SDS-MLD-11")]
    [Trait("Requirement", "SDS-MLD-14")]
    [Trait("Requirement", "SDS-MLD-15")]
    [Trait("Requirement", "SDS-MLD-17")]
    [Trait("Requirement", "SDS-MLD-18")]
    [Trait("Requirement", "SDS-MLD-50")]
    [Trait("Requirement", "SDS-MLD-51")]
    public async Task Action_calls_its_method_on_ActiveJobValues_of_the_first_Interface_and_a_Good_reply_is_accepted(string action)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, TwoInterfaces);
        await using var _ = device;
        device.Reply = GoodReply;

        var result = await PostActionAsync(client, deviceId, action);

        AssertResult(result, accepted: true, reason: null);
        var request = Assert.Single(device.Requests);
        Assert.Equal("IMM_First", request.Body["interfaceName"]!.GetValue<string>());
        Assert.Equal("http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#Jobs/http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#ActiveJobValues", request.Body["objectPath"]!.GetValue<string>());
        Assert.Equal(action, request.Body["methodName"]!.GetValue<string>());
        Assert.Empty(request.Body["inputs"]!.AsArray());
        Assert.False(string.IsNullOrEmpty(request.ReplyTo));
        Assert.True(Guid.TryParse(request.CorrelationId, out var _));
        Assert.Equal("application/json", request.ContentType);
    }

    [Theory]
    [InlineData("startJob")]
    [InlineData("SetCyclicJobData")]
    [Trait("Requirement", "SDS-MLD-14")]
    public async Task Unknown_action_answers_400_and_makes_no_call(string action)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, TwoInterfaces);
        await using var _ = device;
        device.Reply = GoodReply;

        using var response = await client.PostAsync(ActionUrl(deviceId, action), content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNoCallAsync(device);
    }

    [Theory]
    [InlineData("""{ "result": 0, "statusCode": 2150891520, "reason": null, "outputs": [] }""", "Bad status 0x80340000")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 0, "outputs": null }""", "Rejected: NotConnected")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 1, "outputs": null }""", "Rejected: FacetMissing")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 2, "outputs": null }""", "Rejected: UnknownMethod")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 3, "outputs": null }""", "Rejected: ConversionFailed")]
    [InlineData("""{ "result": 2, "statusCode": null, "reason": null, "outputs": null }""", "Outcome unknown")]
    [Trait("Requirement", "FDS-MLD-08.2")]
    [Trait("Requirement", "FDS-MLD-08.3")]
    [Trait("Requirement", "FDS-MLD-08.6")]
    [Trait("Requirement", "SDS-MLD-17")]
    [Trait("Requirement", "SDS-MLD-19")]
    [Trait("Requirement", "SDS-MLD-20")]
    [Trait("Requirement", "SDS-MLD-22")]
    [Trait("Requirement", "SDS-MLD-51")]
    public async Task Failed_reply_answers_not_accepted_with_its_reason(string reply, string reason)
    {
        var (result, _) = await CallWithReplyAsync(reply);

        AssertResult(result, accepted: false, reason);
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-07.9")]
    [Trait("Requirement", "FDS-MLD-08.4")]
    [Trait("Requirement", "SDS-MLD-12")]
    [Trait("Requirement", "SDS-MLD-17")]
    [Trait("Requirement", "SDS-MLD-21")]
    [Trait("Requirement", "SDS-MLD-50")]
    [Trait("Requirement", "SDS-MLD-51")]
    public async Task No_reply_answers_not_accepted_with_no_reply_in_time_after_10_s()
    {
        var (result, time) = await CallWithReplyAsync(reply: null);

        Assert.InRange(time, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(13));
        AssertResult(result, accepted: false, "no reply in time");
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-08.1")]
    [Trait("Requirement", "SDS-MLD-11")]
    public async Task Reply_with_another_CorrelationId_is_ignored()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, TwoInterfaces);
        await using var _ = device;
        device.StrayReply = """{ "result": 1, "statusCode": null, "reason": 3, "outputs": null }""";
        device.Reply = GoodReply;

        var result = await PostActionAsync(client, deviceId, "FinishJob");

        AssertResult(result, accepted: true, reason: null);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"interfaces":[]}""")]
    [InlineData("""{"interfaces":[{"identification":{}}]}""")]
    [InlineData("""{"deviceId":"00000000-0000-0000-0000-000000000000"}""")]
    [Trait("Requirement", "FDS-MLD-08.3")]
    [Trait("Requirement", "SDS-MLD-16")]
    [Trait("Requirement", "SDS-MLD-17")]
    [Trait("Requirement", "SDS-MLD-51")]
    public async Task Device_without_a_Machine_description_with_an_Interface_answers_rejected_and_makes_no_call(string? content)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, content);
        await using var _ = device;
        device.Reply = GoodReply;

        var result = await PostActionAsync(client, deviceId, "StartJob");

        AssertResult(result, accepted: false, "No Machine description with an Interface");
        await AssertNoCallAsync(device);
    }

    [Theory]
    [InlineData("""{ "result": 7, "statusCode": null, "reason": null, "outputs": null }""")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 9, "outputs": null }""")]
    [Trait("Requirement", "FDS-MLD-09.2")]
    [Trait("Requirement", "SDS-MLD-23")]
    public async Task Reply_with_an_undefined_result_or_reason_answers_500(string reply)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, TwoInterfaces);
        await using var _ = device;
        device.Reply = reply;

        using var response = await client.PostAsync(ActionUrl(deviceId, "StartJob"), content: null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Single(device.Requests);
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-09.2")]
    [Trait("Requirement", "SDS-MLD-13")]
    public async Task Unreachable_broker_answers_500()
    {
        var management = new FakeManagementService();
        var deviceId = management.AddDevice("imm");
        management.SetMachineDescription(deviceId, TwoInterfaces);
        await using var service = new TagServiceFactory(UnreachableBroker, management);
        var client = service.CreateClient();

        using var response = await client.PostAsync(ActionUrl(deviceId, "StartJob"), content: null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FDS-MLD-09.2")]
    [Trait("Requirement", "SDS-MLD-03")]
    public async Task Unreachable_ManagementService_answers_500_and_makes_no_call()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        await using var connection = await broker.ConnectAsync();
        var (deviceId, device) = await ArrangeAsync(service, connection, TwoInterfaces);
        await using var _ = device;
        device.Reply = GoodReply;
        service.Management.Unreachable = true;

        using var response = await client.PostAsync(ActionUrl(deviceId, "StartJob"), content: null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertNoCallAsync(device);
    }
}
