using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using RabbitMQ.Client;
using Scada.JobService.IntegrationTests.Rig;
using Scada.JobService.Persistence;

namespace Scada.JobService.IntegrationTests.SystemTests;

/// <summary>
/// Sending the jobs of one day end to end: one SendCyclicJobList call per device on the broker, fake device services, and the stored send states.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobSendDayTests(MessagingFixture rig)
{
    private const string Euromap77Settings = """{"endpointUrl":"opc.tcp://plc.example:4840","interfaceProfile":"Euromap77"}""";
    private const string GoodReply = """{ "result": 0, "statusCode": 0, "reason": null, "outputs": [] }""";
    private const string UnknownMethodReply = """{ "result": 1, "statusCode": null, "reason": 2, "outputs": null }""";

    // Time to watch for a call that must not arrive. Every call is published before the send-day endpoint answers.
    private static readonly TimeSpan NoCallPeriod = TimeSpan.FromMilliseconds(500);

    private static readonly string[] ListElementFields =
    [
        "JobName", "JobDescription", "JobClassification", "CustomerName", "ProductionDatasetName", "ProductionDatasetDescription",
        "Material", "ProductName", "ProductDescription", "JobPriority", "PlannedStart", "PlannedProductionTime", "LatestEnd",
        "NominalParts", "NominalBoxParts", "ExpectedCycleTime", "MouldId", "NumCavities",
    ];

    /// <summary>A EUROMAP 77 device with a Machine description of Interface <paramref name="interfaceName"/> and its fake device service.</summary>
    private static async Task<(Guid DeviceId, FakeDeviceService Device)> AddDeviceAsync(
        JobServiceFactory service, IConnection connection, string? reply, string interfaceName = "IMM_Example")
    {
        var deviceId = service.Management.AddDevice(Euromap77Settings);
        service.Management.SetMachineDescription(deviceId, FakeManagementService.DiscoveryResult(deviceId, interfaceName));
        var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = reply;
        return (deviceId, device);
    }

    private static async Task SendDayAsync(HttpClient client, DateOnly day)
    {
        using var response = await client.PostAsync($"{JobApi.Jobs}/send-day?day={JobApi.Day(day)}", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    private static string ExpectedPlannedStart(DateOnly day, string start)
    {
        var local = day.ToDateTime(TimeOnly.ParseExact(start, "HH:mm", CultureInfo.InvariantCulture), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, TimeZoneInfo.Local).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    private static Task AssertNoCallAsync(FakeDeviceService device) =>
        Eventually.NeverAsync(() => !device.Requests.IsEmpty, NoCallPeriod, () => "a method call arrived at the device");

    private static async Task AssertStateAsync(HttpClient client, Guid jobId, JobSendState state, string? reason)
    {
        var job = (await JobApi.GetAsync(client, jobId))!;
        Assert.Equal((int)state, job["sendState"]!.GetValue<int>());
        Assert.Equal(reason, job["sendFailureReason"]?.GetValue<string>());
        if (state == JobSendState.SendFailed)
        {
            Assert.Null(job["sentAt"]);
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-11.3")]
    [Trait("Requirement", "FDS-JOB-11.4")]
    [Trait("Requirement", "FDS-JOB-11.5")]
    [Trait("Requirement", "FDS-JOB-11.6")]
    [Trait("Requirement", "FDS-JOB-11.7")]
    [Trait("Requirement", "FDS-JOB-11.8")]
    [Trait("Requirement", "FDS-JOB-11.9")]
    [Trait("Requirement", "FDS-JOB-11.10")]
    [Trait("Requirement", "FDS-JOB-11.14")]
    [Trait("Requirement", "FDS-JOB-11.16")]
    [Trait("Requirement", "SDS-JOB-130")]
    [Trait("Requirement", "SDS-JOB-132")]
    [Trait("Requirement", "SDS-JOB-133")]
    [Trait("Requirement", "SDS-JOB-135")]
    [Trait("Requirement", "SDS-JOB-136")]
    [Trait("Requirement", "SDS-JOB-137")]
    [Trait("Requirement", "SDS-JOB-138")]
    [Trait("Requirement", "SDS-JOB-139")]
    [Trait("Requirement", "SDS-JOB-140")]
    [Trait("Requirement", "SDS-JOB-141")]
    [Trait("Requirement", "SDS-JOB-142")]
    [Trait("Requirement", "SDS-JOB-144")]
    [Trait("Requirement", "SDS-JOB-158")]
    [Trait("Requirement", "SDS-JOB-164")]
    public async Task Send_day_makes_one_SendCyclicJobList_call_per_device_with_its_jobs_in_planned_start_order()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (deviceA, fakeA) = await AddDeviceAsync(service, connection, GoodReply, "IMM_A");
        await using var _ = fakeA;
        var (deviceB, fakeB) = await AddDeviceAsync(service, connection, GoodReply, "IMM_B");
        await using var __ = fakeB;
        var day = JobApi.UniqueDay();
        var lateA = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, day, "a-late", "22:45"));
        var equalB = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, day, "b-equal", "07:00"));
        var equalA = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, day, "a-equal", "07:00"));
        var onlyB = await JobApi.CreateAsync(client, JobApi.NewJob(deviceB, day, "only-b", "13:05"));
        var otherDay = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, day.AddDays(1), "other-day"));

        await SendDayAsync(client, day);

        var requestA = Assert.Single(fakeA.Requests).Body;
        Assert.Equal("IMM_A", requestA["interfaceName"]!.GetValue<string>());
        Assert.Equal("http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#Jobs", requestA["objectPath"]!.GetValue<string>());
        Assert.Equal("http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#SendCyclicJobList", requestA["methodName"]!.GetValue<string>());
        var list = Assert.Single(requestA["inputs"]!.AsArray())!.AsArray();
        Assert.Equal(["a-equal", "b-equal", "a-late"], list.Select(e => e!["JobName"]!.GetValue<string>()).ToList());

        var element = list[0]!.AsObject();
        Assert.Equal(ListElementFields, element.Select(m => m.Key).ToList());
        var expected = new JsonObject
        {
            ["JobName"] = "a-equal",
            ["JobDescription"] = "Housing, black",
            ["JobClassification"] = "",
            ["CustomerName"] = "Example Customer",
            ["ProductionDatasetName"] = "DS-4711",
            ["ProductionDatasetDescription"] = "Dataset for housing",
            ["Material"] = new JsonArray("PA6 GF30"),
            ["ProductName"] = new JsonArray("Housing"),
            ["ProductDescription"] = new JsonArray("Ünïcode ✓ and \"quotes\""),
            ["JobPriority"] = "",
            ["PlannedStart"] = ExpectedPlannedStart(day, "07:00"),
            ["PlannedProductionTime"] = 0,
            ["LatestEnd"] = "0001-01-01T00:00:00Z",
            ["NominalParts"] = 5_000_000_000L,
            ["NominalBoxParts"] = 250,
            ["ExpectedCycleTime"] = 12500.0,
            ["MouldId"] = "M-0815",
            ["NumCavities"] = 4,
        };
        Assert.True(JsonNode.DeepEquals(expected, element), $"element was {element.ToJsonString()}");
        Assert.Equal("5000000000", element["NominalParts"]!.ToJsonString());
        Assert.Equal("250", element["NominalBoxParts"]!.ToJsonString());
        Assert.Equal("4", element["NumCavities"]!.ToJsonString());
        Assert.Equal(JsonValueKind.Number, element["PlannedProductionTime"]!.GetValueKind());
        Assert.Equal(ExpectedPlannedStart(day, "22:45"), list[2]!["PlannedStart"]!.GetValue<string>());

        var requestB = Assert.Single(fakeB.Requests).Body;
        Assert.Equal("IMM_B", requestB["interfaceName"]!.GetValue<string>());
        var listB = Assert.Single(requestB["inputs"]!.AsArray())!.AsArray();
        Assert.Equal("only-b", Assert.Single(listB)!["JobName"]!.GetValue<string>());
        Assert.Equal(ExpectedPlannedStart(day, "13:05"), listB[0]!["PlannedStart"]!.GetValue<string>());

        foreach (var jobId in new[] { lateA, equalB, equalA, onlyB })
        {
            await AssertStateAsync(client, jobId, JobSendState.Sent, null);
            Assert.NotNull((await JobApi.GetAsync(client, jobId))!["sentAt"]);
        }

        await AssertStateAsync(client, otherDay, JobSendState.NotSent, null);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-11.11")]
    [Trait("Requirement", "FDS-JOB-11.12")]
    [Trait("Requirement", "FDS-JOB-11.13")]
    [Trait("Requirement", "FDS-JOB-11.14")]
    [Trait("Requirement", "FDS-JOB-11.15")]
    [Trait("Requirement", "SDS-JOB-132")]
    [Trait("Requirement", "SDS-JOB-134")]
    [Trait("Requirement", "SDS-JOB-142")]
    [Trait("Requirement", "SDS-JOB-143")]
    [Trait("Requirement", "SDS-JOB-144")]
    [Trait("Requirement", "SDS-JOB-159")]
    public async Task Send_day_sets_each_device_s_jobs_from_its_checks_and_reply_and_still_sends_the_others()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var day = JobApi.UniqueDay();

        var notEuromap = service.Management.AddDevice();
        service.Management.SetMachineDescription(notEuromap, FakeManagementService.DiscoveryResult(notEuromap));
        await using var notEuromapFake = await FakeDeviceService.StartAsync(connection, notEuromap);
        notEuromapFake.Reply = GoodReply;
        var noInterface = service.Management.AddDevice(Euromap77Settings);
        await using var noInterfaceFake = await FakeDeviceService.StartAsync(connection, noInterface);
        noInterfaceFake.Reply = GoodReply;
        var (badStatus, badStatusFake) = await AddDeviceAsync(
            service, connection, """{ "result": 0, "statusCode": 2150891520, "reason": null, "outputs": [] }""");
        await using var _ = badStatusFake;
        var (noList, noListFake) = await AddDeviceAsync(service, connection, UnknownMethodReply);
        await using var __ = noListFake;
        var (good, goodFake) = await AddDeviceAsync(service, connection, GoodReply);
        await using var ___ = goodFake;

        var notEuromapJobs = new[]
        {
            await JobApi.CreateAsync(client, JobApi.NewJob(notEuromap, day, "n1", "06:00")),
            await JobApi.CreateAsync(client, JobApi.NewJob(notEuromap, day, "n2", "07:00")),
        };
        var noInterfaceJob = await JobApi.CreateAsync(client, JobApi.NewJob(noInterface, day));
        var badStatusJob = await JobApi.CreateAsync(client, JobApi.NewJob(badStatus, day));
        var noListJobs = new[]
        {
            await JobApi.CreateAsync(client, JobApi.NewJob(noList, day, "l1", "06:00")),
            await JobApi.CreateAsync(client, JobApi.NewJob(noList, day, "l2", "07:00")),
        };
        var goodJob = await JobApi.CreateAsync(client, JobApi.NewJob(good, day));
        await JobApi.SetSendStateAsync(service, noListJobs[0], JobSendState.Sent, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), null);

        await SendDayAsync(client, day);

        foreach (var jobId in notEuromapJobs)
        {
            await AssertStateAsync(client, jobId, JobSendState.SendFailed, "Device is not a EUROMAP 77 device");
        }

        await AssertStateAsync(client, noInterfaceJob, JobSendState.SendFailed, "No Machine description with an Interface");
        await AssertStateAsync(client, badStatusJob, JobSendState.SendFailed, "Bad status 0x80340000");
        foreach (var jobId in noListJobs)
        {
            await AssertStateAsync(client, jobId, JobSendState.SendFailed, "Machine does not support job lists");
        }

        await AssertStateAsync(client, goodJob, JobSendState.Sent, null);
        Assert.Single(badStatusFake.Requests);
        Assert.Single(noListFake.Requests);
        Assert.Equal("http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#SendCyclicJobList", Assert.Single(goodFake.Requests).Body["methodName"]!.GetValue<string>());
        await AssertNoCallAsync(notEuromapFake);
        await AssertNoCallAsync(noInterfaceFake);
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-11.2")]
    [Trait("Requirement", "SDS-JOB-24")]
    [Trait("Requirement", "SDS-JOB-130")]
    [InlineData("")]
    [InlineData("?day=")]
    [InlineData("?day=24.12.2026")]
    public async Task Send_day_without_a_valid_day_returns_422_on_item_day(string query)
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();

        using var response = await client.PostAsync($"{JobApi.Jobs}/send-day{query}", content: null);

        var errors = await JobApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["day"], errors.Select(e => e.Key).ToList());
    }
}
