using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Scada.ManagementService.IntegrationTests.Rig;
using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// Sending a job end to end: the send endpoint, the method call on the broker, a fake device service, and the stored send state.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobSendTests(MessagingFixture rig)
{
    private const string Euromap77Settings = """{"endpointUrl":"opc.tcp://plc.example:4840","interfaceProfile":"Euromap77"}""";
    private const string GoodReply = """{ "result": 0, "statusCode": 0, "reason": null, "outputs": [] }""";

    // Port 1 on the loopback address refuses the connection at once.
    private static readonly Uri UnreachableBroker = new("amqp://127.0.0.1:1/");

    // Time to watch for a call that must not arrive. A call is published before the send endpoint answers.
    private static readonly TimeSpan NoCallPeriod = TimeSpan.FromMilliseconds(500);

    private static async Task<Guid> CreateDeviceAsync(HttpClient client, string settings)
    {
        var device = DeviceApi.NewDevice();
        device["settings"] = settings;
        return await DeviceApi.CreateAsync(client, device);
    }

    private static async Task StoreMachineDescriptionAsync(ManagementServiceFactory service, Guid deviceId, string content)
    {
        await using var scope = service.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
        db.MachineDescriptions.Add(new MachineDescription { DeviceId = deviceId, ReportTime = DateTime.UtcNow, Content = content });
        await db.SaveChangesAsync();
    }

    /// <summary>A EUROMAP 77 device with a Machine description of Interface IMM_Example, a job for it, and a fake device service.</summary>
    private async Task<(Guid JobId, JsonObject Job, FakeDeviceService Device)> ArrangeAsync(
        ManagementServiceFactory service, HttpClient client, IConnection connection)
    {
        var deviceId = await CreateDeviceAsync(client, Euromap77Settings);
        await StoreMachineDescriptionAsync(
            service, deviceId, Encoding.UTF8.GetString(MachineDescriptionApi.NewResult(deviceId, DateTime.UtcNow, "IMM_Example")));
        var job = JobApi.NewJob(deviceId, JobApi.UniqueDay());
        var jobId = await JobApi.CreateAsync(client, job);
        return (jobId, job, await FakeDeviceService.StartAsync(connection, deviceId));
    }

    private static async Task<JsonObject> SendAsync(HttpClient client, Guid jobId)
    {
        using var response = await client.PostAsync($"{JobApi.Jobs}/{jobId}/send", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static Task AssertNoCallAsync(FakeDeviceService device) =>
        Eventually.NeverAsync(() => !device.Requests.IsEmpty, NoCallPeriod, () => "a method call arrived at the device");

    private static void AssertSendFailed(JsonObject job, string reason)
    {
        Assert.Equal((int)JobSendState.SendFailed, job["sendState"]!.GetValue<int>());
        Assert.Null(job["sentAt"]);
        Assert.Equal(reason, job["sendFailureReason"]!.GetValue<string>());
    }

    /// <summary>
    /// Sends a job whose stored state is Sent, lets the fake device answer <paramref name="reply"/>,
    /// and returns the returned job and the time the send call took.
    /// </summary>
    private async Task<(JsonObject Job, TimeSpan SendTime)> SendSentJobWithReplyAsync(string? reply)
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (jobId, _, device) = await ArrangeAsync(service, client, connection);
        await using var _ = device;
        await JobApi.SetSendStateAsync(service, jobId, JobSendState.Sent, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), null);
        device.Reply = reply;

        var watch = Stopwatch.StartNew();
        var returned = await SendAsync(client, jobId);
        var sendTime = watch.Elapsed;

        Assert.Single(device.Requests);
        Assert.True(JsonNode.DeepEquals(returned, await JobApi.GetAsync(client, jobId)));
        return (returned, sendTime);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-06.1")]
    [Trait("Requirement", "FDS-JOB-06.2")]
    [Trait("Requirement", "FDS-JOB-06.3")]
    [Trait("Requirement", "FDS-JOB-06.4")]
    [Trait("Requirement", "FDS-JOB-06.5")]
    [Trait("Requirement", "FDS-JOB-06.6")]
    [Trait("Requirement", "FDS-JOB-06.7")]
    [Trait("Requirement", "FDS-JOB-06.8")]
    [Trait("Requirement", "FDS-JOB-07.1")]
    [Trait("Requirement", "FDS-JOB-07.2")]
    [Trait("Requirement", "FDS-JOB-08.2")]
    [Trait("Requirement", "FDS-JOB-08.3")]
    [Trait("Requirement", "FDS-JOB-08.9")]
    [Trait("Requirement", "FDS-JOB-08.10")]
    [Trait("Requirement", "SDS-JOB-33")]
    [Trait("Requirement", "SDS-JOB-34")]
    [Trait("Requirement", "SDS-JOB-35")]
    [Trait("Requirement", "SDS-JOB-36")]
    [Trait("Requirement", "SDS-JOB-38")]
    [Trait("Requirement", "SDS-JOB-39")]
    [Trait("Requirement", "SDS-JOB-40")]
    [Trait("Requirement", "SDS-JOB-41")]
    [Trait("Requirement", "SDS-JOB-42")]
    [Trait("Requirement", "SDS-JOB-43")]
    [Trait("Requirement", "SDS-JOB-44")]
    [Trait("Requirement", "SDS-JOB-45")]
    [Trait("Requirement", "SDS-JOB-46")]
    [Trait("Requirement", "SDS-JOB-47")]
    [Trait("Requirement", "SDS-JOB-48")]
    [Trait("Requirement", "SDS-JOB-49")]
    [Trait("Requirement", "SDS-JOB-50")]
    [Trait("Requirement", "SDS-JOB-52")]
    [Trait("Requirement", "SDS-JOB-55")]
    [Trait("Requirement", "SDS-JOB-61")]
    [Trait("Requirement", "SDS-JOB-99")]
    [Trait("Requirement", "SDS-JOB-100")]
    [Trait("Requirement", "SDS-JOB-103")]
    public async Task Good_reply_after_one_SetCyclicJobData_call_with_the_14_inputs_sets_Sent()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (jobId, job, device) = await ArrangeAsync(service, client, connection);
        await using var _ = device;
        await JobApi.SetSendStateAsync(service, jobId, JobSendState.SendFailed, null, "Outcome unknown");
        device.Reply = GoodReply;
        var before = DateTime.UtcNow;

        var returned = await SendAsync(client, jobId);

        var after = DateTime.UtcNow;
        var request = Assert.Single(device.Requests);
        Assert.Equal("application/json", request.ContentType);
        Assert.False(string.IsNullOrEmpty(request.ReplyTo));
        Assert.False(string.IsNullOrEmpty(request.CorrelationId));
        Assert.Equal("IMM_Example", request.Body["interfaceName"]!.GetValue<string>());
        Assert.Equal("Jobs/JobInPreparation", request.Body["objectPath"]!.GetValue<string>());
        Assert.Equal("SetCyclicJobData", request.Body["methodName"]!.GetValue<string>());
        var expectedInputs = new JsonArray(
            job["jobName"]!.GetValue<string>(),
            "Housing, black",
            "Example Customer",
            "DS-4711",
            "Dataset for housing",
            new JsonArray("PA6 GF30"),
            new JsonArray("Housing"),
            new JsonArray("Ünïcode ✓ and \"quotes\""),
            true,
            5_000_000_000L,
            250,
            12500.0,
            "M-0815",
            4);
        Assert.True(
            JsonNode.DeepEquals(expectedInputs, request.Body["inputs"]),
            $"inputs were {request.Body["inputs"]!.ToJsonString()}");
        var inputs = request.Body["inputs"]!.AsArray();
        foreach (var index in new[] { 0, 1, 2, 3, 4, 12 })
        {
            Assert.Equal(JsonValueKind.String, inputs[index]!.GetValueKind());
        }

        foreach (var index in new[] { 5, 6, 7 })
        {
            var array = inputs[index]!.AsArray();
            Assert.Equal(JsonValueKind.String, Assert.Single(array)!.GetValueKind());
        }

        Assert.Equal(JsonValueKind.True, inputs[8]!.GetValueKind());
        foreach (var index in new[] { 9, 10, 11, 13 })
        {
            Assert.Equal(JsonValueKind.Number, inputs[index]!.GetValueKind());
        }

        // Integers go out as JSON integers, with no decimal point or exponent.
        Assert.Equal("5000000000", inputs[9]!.ToJsonString());
        Assert.Equal("250", inputs[10]!.ToJsonString());
        Assert.Equal("4", inputs[13]!.ToJsonString());
        Assert.InRange(request.Body["requestTimestamp"]!.GetValue<DateTime>().ToUniversalTime(), before.AddSeconds(-1), after.AddSeconds(1));

        Assert.Equal((int)JobSendState.Sent, returned["sendState"]!.GetValue<int>());
        Assert.InRange(returned["sentAt"]!.GetValue<DateTime>().ToUniversalTime(), before.AddSeconds(-1), after.AddSeconds(1));
        Assert.Null(returned["sendFailureReason"]);
        var stored = (await JobApi.GetAsync(client, jobId))!;
        // PostgreSQL keeps microseconds, so the stored time may lose the last tick digit of the returned one.
        Assert.InRange(
            stored["sentAt"]!.GetValue<DateTime>() - returned["sentAt"]!.GetValue<DateTime>(),
            TimeSpan.FromMicroseconds(-1),
            TimeSpan.Zero);
        stored.Remove("sentAt");
        returned.Remove("sentAt");
        Assert.True(JsonNode.DeepEquals(returned, stored));
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-06.6")]
    [Trait("Requirement", "FDS-JOB-08.2")]
    [Trait("Requirement", "SDS-JOB-52")]
    public async Task A_reply_with_another_CorrelationId_is_ignored_and_the_own_reply_is_applied()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (jobId, _, device) = await ArrangeAsync(service, client, connection);
        await using var _ = device;
        device.StrayReply = """{ "result": 1, "statusCode": null, "reason": 3, "outputs": null }""";
        device.Reply = GoodReply;

        var returned = await SendAsync(client, jobId);

        Assert.Single(device.Requests);
        Assert.Equal((int)JobSendState.Sent, returned["sendState"]!.GetValue<int>());
        Assert.Null(returned["sendFailureReason"]);
        Assert.Equal((int)JobSendState.Sent, (await JobApi.GetAsync(client, jobId))!["sendState"]!.GetValue<int>());
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-06.8")]
    [Trait("Requirement", "FDS-JOB-06.9")]
    [Trait("Requirement", "FDS-JOB-06.10")]
    [Trait("Requirement", "SDS-JOB-35")]
    [Trait("Requirement", "SDS-JOB-45")]
    [Trait("Requirement", "SDS-JOB-48")]
    [Trait("Requirement", "SDS-JOB-99")]
    public async Task A_sent_job_is_sent_again_with_the_data_stored_at_the_second_send()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (jobId, job, device) = await ArrangeAsync(service, client, connection);
        await using var _ = device;
        device.Reply = GoodReply;
        await SendAsync(client, jobId);
        job["jobName"] = "JOB_CHANGED";
        using (var put = await JobApi.PutAsync(client, jobId, job))
        {
            Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        }

        var returned = await SendAsync(client, jobId);

        var requests = device.Requests.ToArray();
        Assert.Equal(2, requests.Length);
        Assert.Equal("JOB_CHANGED", requests[1].Body["inputs"]![0]!.GetValue<string>());
        Assert.NotEqual(requests[0].CorrelationId, requests[1].CorrelationId);
        Assert.Equal((int)JobSendState.Sent, returned["sendState"]!.GetValue<int>());
        Assert.Equal("JOB_CHANGED", returned["jobName"]!.GetValue<string>());
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-08.5")]
    [Trait("Requirement", "FDS-JOB-08.8")]
    [Trait("Requirement", "FDS-JOB-08.9")]
    [Trait("Requirement", "FDS-JOB-08.11")]
    [Trait("Requirement", "SDS-JOB-56")]
    [Trait("Requirement", "SDS-JOB-61")]
    [Trait("Requirement", "SDS-JOB-100")]
    public async Task Bad_status_reply_sets_Send_failed_with_the_status_and_drops_the_send_time()
    {
        var (returned, _) = await SendSentJobWithReplyAsync("""{ "result": 0, "statusCode": 2150891520, "reason": null, "outputs": [] }""");

        AssertSendFailed(returned, "Bad status 0x80340000");
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-08.4")]
    [Trait("Requirement", "FDS-JOB-08.8")]
    [Trait("Requirement", "FDS-JOB-08.11")]
    [Trait("Requirement", "SDS-JOB-57")]
    [Trait("Requirement", "SDS-JOB-100")]
    public async Task Rejected_reply_sets_Send_failed_with_the_rejection_reason()
    {
        var (returned, _) = await SendSentJobWithReplyAsync("""{ "result": 1, "statusCode": null, "reason": 3, "outputs": null }""");

        AssertSendFailed(returned, "Rejected: ConversionFailed");
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-08.6")]
    [Trait("Requirement", "FDS-JOB-08.8")]
    [Trait("Requirement", "FDS-JOB-08.11")]
    [Trait("Requirement", "SDS-JOB-58")]
    [Trait("Requirement", "SDS-JOB-100")]
    public async Task Outcome_unknown_reply_sets_Send_failed_with_outcome_unknown()
    {
        var (returned, _) = await SendSentJobWithReplyAsync("""{ "result": 2, "statusCode": null, "reason": null, "outputs": null }""");

        AssertSendFailed(returned, "Outcome unknown");
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-08.1")]
    [Trait("Requirement", "FDS-JOB-08.7")]
    [Trait("Requirement", "FDS-JOB-08.8")]
    [Trait("Requirement", "FDS-JOB-08.11")]
    [Trait("Requirement", "SDS-JOB-51")]
    [Trait("Requirement", "SDS-JOB-59")]
    [Trait("Requirement", "SDS-JOB-101")]
    public async Task No_reply_sets_Send_failed_with_no_reply_in_time_after_10_s()
    {
        var (returned, sendTime) = await SendSentJobWithReplyAsync(reply: null);

        Assert.InRange(sendTime, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(13));
        AssertSendFailed(returned, "no reply in time");
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-07.6")]
    [Trait("Requirement", "SDS-JOB-31")]
    [Trait("Requirement", "SDS-JOB-102")]
    public async Task Sending_a_missing_job_answers_404_job_not_found()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();

        using var response = await client.PostAsync($"{JobApi.Jobs}/{Guid.NewGuid()}/send", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Job not found", problem!["title"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("""{"endpointUrl":"opc.tcp://plc.example:4840"}""")]
    [InlineData("""{"endpointUrl":"opc.tcp://plc.example:4840","interfaceProfile":"None"}""")]
    [InlineData("""{"interfaceProfile":1}""")]
    [InlineData("""["Euromap77"]""")]
    [InlineData("not json")]
    [Trait("Requirement", "FDS-JOB-07.1")]
    [Trait("Requirement", "FDS-JOB-07.4")]
    [Trait("Requirement", "SDS-JOB-36")]
    [Trait("Requirement", "SDS-JOB-37")]
    [Trait("Requirement", "SDS-JOB-60")]
    [Trait("Requirement", "SDS-JOB-102")]
    public async Task Device_without_Euromap77_gets_Send_failed_and_no_call(string settings)
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var deviceId = await CreateDeviceAsync(client, settings);
        await StoreMachineDescriptionAsync(
            service, deviceId, Encoding.UTF8.GetString(MachineDescriptionApi.NewResult(deviceId, DateTime.UtcNow)));
        await using var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = GoodReply;
        var job = JobApi.NewJob(deviceId, JobApi.UniqueDay());
        var jobId = await JobApi.CreateAsync(client, job);
        await JobApi.SetSendStateAsync(service, jobId, JobSendState.Sent, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), null);

        var returned = await SendAsync(client, jobId);

        AssertSendFailed(returned, "Device is not a EUROMAP 77 device");
        Assert.True(JsonNode.DeepEquals(job, JobApi.Items(returned)));
        Assert.True(JsonNode.DeepEquals(returned, await JobApi.GetAsync(client, jobId)));
        await AssertNoCallAsync(device);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-07.1")]
    [Trait("Requirement", "FDS-JOB-07.4")]
    [Trait("Requirement", "SDS-JOB-37")]
    [Trait("Requirement", "SDS-JOB-102")]
    public async Task Job_of_an_archived_device_gets_Send_failed_and_no_call()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (jobId, job, device) = await ArrangeAsync(service, client, connection);
        await using var _ = device;
        device.Reply = GoodReply;
        using (var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{job["deviceId"]!.GetValue<string>()}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        var returned = await SendAsync(client, jobId);

        AssertSendFailed(returned, "Device is not a EUROMAP 77 device");
        await AssertNoCallAsync(device);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"interfaces":[]}""")]
    [InlineData("""{"deviceId":"00000000-0000-0000-0000-000000000000"}""")]
    [Trait("Requirement", "FDS-JOB-07.2")]
    [Trait("Requirement", "FDS-JOB-07.5")]
    [Trait("Requirement", "SDS-JOB-38")]
    [Trait("Requirement", "SDS-JOB-60")]
    [Trait("Requirement", "SDS-JOB-102")]
    public async Task Device_without_a_Machine_description_with_an_Interface_gets_Send_failed_and_no_call(string? content)
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var deviceId = await CreateDeviceAsync(client, Euromap77Settings);
        if (content is not null)
        {
            await StoreMachineDescriptionAsync(service, deviceId, content);
        }

        await using var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = GoodReply;
        var job = JobApi.NewJob(deviceId, JobApi.UniqueDay());
        var jobId = await JobApi.CreateAsync(client, job);

        var returned = await SendAsync(client, jobId);

        AssertSendFailed(returned, "No Machine description with an Interface");
        Assert.True(JsonNode.DeepEquals(job, JobApi.Items(returned)));
        await AssertNoCallAsync(device);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-07.3")]
    [Trait("Requirement", "SDS-JOB-38")]
    [Trait("Requirement", "SDS-JOB-102")]
    public async Task Machine_description_with_two_Interfaces_sends_to_the_first()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var deviceId = await CreateDeviceAsync(client, Euromap77Settings);
        await StoreMachineDescriptionAsync(service, deviceId, """{"interfaces":[{"name":"IMM_First"},{"name":"IMM_Second"}]}""");
        await using var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = GoodReply;
        var jobId = await JobApi.CreateAsync(client, JobApi.NewJob(deviceId, JobApi.UniqueDay()));

        var returned = await SendAsync(client, jobId);

        Assert.Equal("IMM_First", Assert.Single(device.Requests).Body["interfaceName"]!.GetValue<string>());
        Assert.Equal((int)JobSendState.Sent, returned["sendState"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("""{ "result": 7, "statusCode": null, "reason": null, "outputs": null }""")]
    [InlineData("""{ "result": 1, "statusCode": null, "reason": 9, "outputs": null }""")]
    [Trait("Requirement", "FDS-JOB-08.4")]
    [Trait("Requirement", "FDS-JOB-08.5")]
    [Trait("Requirement", "SDS-JOB-62")]
    public async Task Reply_with_an_undefined_result_or_reason_answers_500_and_keeps_the_send_state(string reply)
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (jobId, _, device) = await ArrangeAsync(service, client, connection);
        await using var _ = device;
        var before = await JobApi.GetAsync(client, jobId);
        device.Reply = reply;

        using var response = await client.PostAsync($"{JobApi.Jobs}/{jobId}/send", content: null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Single(device.Requests);
        Assert.True(JsonNode.DeepEquals(before, await JobApi.GetAsync(client, jobId)));
    }

    [Fact]
    [Trait("Requirement", "SDS-JOB-53")]
    public async Task Unreachable_broker_answers_500_and_keeps_the_send_state()
    {
        await using var setup = rig.StartService();
        var setupClient = setup.CreateClient();
        var deviceId = await CreateDeviceAsync(setupClient, Euromap77Settings);
        await StoreMachineDescriptionAsync(
            setup, deviceId, Encoding.UTF8.GetString(MachineDescriptionApi.NewResult(deviceId, DateTime.UtcNow)));
        var jobId = await JobApi.CreateAsync(setupClient, JobApi.NewJob(deviceId, JobApi.UniqueDay()));
        await JobApi.SetSendStateAsync(setup, jobId, JobSendState.SendFailed, null, "no reply in time");
        var before = await JobApi.GetAsync(setupClient, jobId);
        await using var service = new ManagementServiceFactory(rig.ConnectionString, brokerUri: UnreachableBroker);
        var client = service.CreateClient();

        using var response = await client.PostAsync($"{JobApi.Jobs}/{jobId}/send", content: null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.True(JsonNode.DeepEquals(before, await JobApi.GetAsync(client, jobId)));
    }
}
