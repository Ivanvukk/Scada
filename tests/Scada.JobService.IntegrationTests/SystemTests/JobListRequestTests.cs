using System.Text.Json.Nodes;
using RabbitMQ.Client;
using Scada.JobService.IntegrationTests.Rig;
using Scada.JobService.Persistence;

namespace Scada.JobService.IntegrationTests.SystemTests;

/// <summary>
/// Answering a machine's request for its job list: the event record, the list call on the broker, and the stored send states.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobListRequestTests(MessagingFixture rig)
{
    private const string Euromap77Settings = """{"endpointUrl":"opc.tcp://plc.example:4840","interfaceProfile":"Euromap77"}""";
    private const string GoodReply = """{ "result": 0, "statusCode": 0, "reason": null, "outputs": [] }""";

    // Two polls of 1 s must be able to pass.
    private static readonly TimeSpan NoCallPeriod = TimeSpan.FromMilliseconds(2500);
    private static readonly TimeSpan AnswerDeadline = TimeSpan.FromSeconds(5);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private static async Task<(Guid DeviceId, FakeDeviceService Device)> AddDeviceAsync(JobServiceFactory service, IConnection connection)
    {
        var deviceId = service.Management.AddDevice(Euromap77Settings);
        service.Management.SetMachineDescription(deviceId, FakeManagementService.DiscoveryResult(deviceId, "IMM_A"));
        var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = GoodReply;
        return (deviceId, device);
    }

    private static Task WaitForPollsAsync(JobServiceFactory service, int more = 1)
    {
        var target = service.Events.Answers + more;
        return Eventually.HoldsAsync(() => service.Events.Answers >= target, AnswerDeadline, "the JobService asks the EventService");
    }

    private static List<string> JobNames(FakeDeviceService device) =>
        Assert.Single(Assert.Single(device.Requests).Body["inputs"]!.AsArray())!.AsArray().Select(e => e!["JobName"]!.GetValue<string>()).ToList();

    [Fact]
    [Trait("Requirement", "FDS-JOB-14.1")]
    [Trait("Requirement", "FDS-JOB-14.2")]
    [Trait("Requirement", "FDS-JOB-14.3")]
    [Trait("Requirement", "SDS-JOB-169")]
    [Trait("Requirement", "SDS-JOB-170")]
    [Trait("Requirement", "SDS-JOB-172")]
    [Trait("Requirement", "SDS-JOB-182")]
    [Trait("Requirement", "SDS-JOB-180")]
    public async Task Request_is_answered_once_with_the_jobs_of_today_of_that_machine_only()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (deviceA, fakeA) = await AddDeviceAsync(service, connection);
        await using var _ = fakeA;
        var (deviceB, fakeB) = await AddDeviceAsync(service, connection);
        await using var __ = fakeB;
        var late = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, Today, "late", "22:00"));
        var early = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, Today, "early", "06:00"));
        var tomorrow = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, Today.AddDays(1), "tomorrow"));
        await JobApi.CreateAsync(client, JobApi.NewJob(deviceB, Today, "other"));
        await WaitForPollsAsync(service);

        // Requests of one machine that one poll finds together get one answer.
        service.Events.AddEvent(deviceA);
        service.Events.AddEvent(deviceA);

        await Eventually.HoldsAsync(() => !fakeA.Requests.IsEmpty, AnswerDeadline, "the machine gets its job list");
        await Eventually.NeverAsync(() => fakeA.Requests.Count > 2 || !fakeB.Requests.IsEmpty, NoCallPeriod, () => "more calls than requests arrived");
        Assert.All(fakeA.Requests, r => Assert.EndsWith("#SendCyclicJobList", r.Body["methodName"]!.GetValue<string>()));
        var names = Assert.Single(fakeA.Requests.First().Body["inputs"]!.AsArray())!.AsArray().Select(e => e!["JobName"]!.GetValue<string>()).ToList();
        Assert.Equal(["early", "late"], names);
        foreach (var (jobId, state) in new[] { (early, JobSendState.Sent), (late, JobSendState.Sent), (tomorrow, JobSendState.NotSent) })
        {
            Assert.Equal((int)state, (await JobApi.GetAsync(client, jobId))!["sendState"]!.GetValue<int>());
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-14.8")]
    [Trait("Requirement", "FDS-JOB-14.5")]
    [Trait("Requirement", "SDS-JOB-171")]
    [Trait("Requirement", "SDS-JOB-182")]
    [Trait("Requirement", "SDS-JOB-180")]
    public async Task Old_requests_and_other_events_get_no_list_and_a_machine_without_jobs_an_empty_one()
    {
        await using var service = rig.StartService();
        await using var connection = await rig.ConnectAsync();
        var (deviceA, fakeA) = await AddDeviceAsync(service, connection);
        await using var _ = fakeA;
        var (deviceB, fakeB) = await AddDeviceAsync(service, connection);
        await using var __ = fakeB;
        service.Events.AddEvent(deviceA);
        var client = service.CreateClient();
        await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, Today));
        await WaitForPollsAsync(service);

        service.Events.AddEvent(deviceA, "CycleParametersEventType");
        service.Events.AddEvent(deviceB);

        await Eventually.HoldsAsync(() => !fakeB.Requests.IsEmpty, AnswerDeadline, "the machine without jobs gets its answer");
        Assert.Empty(JobNames(fakeB));
        await Eventually.NeverAsync(() => !fakeA.Requests.IsEmpty, NoCallPeriod, () => "a method call arrived");
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-14.6")]
    [Trait("Requirement", "SDS-JOB-173")]
    [Trait("Requirement", "SDS-JOB-180")]
    public async Task Request_during_an_EventService_outage_is_answered_after_it()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (deviceId, device) = await AddDeviceAsync(service, connection);
        await using var _ = device;
        await JobApi.CreateAsync(client, JobApi.NewJob(deviceId, Today, "only"));
        await WaitForPollsAsync(service);

        service.Events.Unreachable = true;
        service.Events.AddEvent(deviceId);
        await Eventually.NeverAsync(() => !device.Requests.IsEmpty, TimeSpan.FromMilliseconds(1500), () => "a method call arrived");
        service.Events.Unreachable = false;

        await Eventually.HoldsAsync(() => !device.Requests.IsEmpty, AnswerDeadline, "the machine gets its job list");
        Assert.Equal(["only"], JobNames(device));
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-14.7")]
    [Trait("Requirement", "SDS-JOB-175")]
    [Trait("Requirement", "SDS-JOB-180")]
    public async Task Failed_answer_does_not_stop_the_next_one()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var (deviceId, device) = await AddDeviceAsync(service, connection);
        await using var _ = device;
        await JobApi.CreateAsync(client, JobApi.NewJob(deviceId, Today, "only"));
        await WaitForPollsAsync(service);
        service.Management.Unreachable = true;
        service.Events.AddEvent(deviceId);
        await WaitForPollsAsync(service, 2);
        service.Management.Unreachable = false;

        service.Events.AddEvent(deviceId);

        await Eventually.HoldsAsync(() => !device.Requests.IsEmpty, AnswerDeadline, "the machine gets its job list");
        Assert.Equal(["only"], JobNames(device));
    }
}
