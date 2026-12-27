using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Scada.JobService.IntegrationTests.Rig;
using Scada.JobService.Jobs;
using Scada.JobService.Persistence;

namespace Scada.JobService.IntegrationTests.SystemTests;

/// <summary>
/// Job queues: the calls that start each next job, the run states, the wait for the user, and each end of a queue.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobQueueTests(MessagingFixture rig)
{
    private const string Euromap77Settings = """{"endpointUrl":"opc.tcp://plc.example:4840","interfaceProfile":"Euromap77"}""";
    private const string GoodReply = """{ "result": 0, "statusCode": 0, "reason": null, "outputs": [] }""";
    private const string BadReply = """{ "result": 0, "statusCode": 2147483648, "reason": null, "outputs": [] }""";
    private const int InProduction = 6;
    private const int Interrupted = 7;
    private const int Finished = 8;
    private static readonly string[] StartCalls = ["SetCyclicJobData", "ResetJobCounters", "StartJob"];

    // Two steps of 1 s must be able to pass.
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(2500);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(6);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>One machine with its fake device service, reported values, and queue.</summary>
    private sealed class Machine(JobServiceFactory service, IConnection connection, HttpClient client, Guid deviceId, FakeDeviceService device) : IAsyncDisposable
    {
        public JobServiceFactory Service => service;

        public HttpClient Client => client;

        public Guid DeviceId => deviceId;

        public FakeDeviceService Device => device;

        public string[] Calls => [.. device.Requests.Select(r => r.Body["methodName"]!.GetValue<string>())];

        public string[] DataNames => [.. device.Requests.Where(r => r.Body["methodName"]!.GetValue<string>() == StartCalls[0])
            .Select(r => r.Body["inputs"]![0]!.GetValue<string>())];

        public void Report(int status, string jobName, string mouldId = "M-0815") => service.Tags.Report(deviceId, status, jobName, mouldId);

        public Task<Guid> AddJobAsync(string name, string start, string mouldId = "M-0815")
        {
            var job = JobApi.NewJob(deviceId, Today, name, start);
            job["mouldId"] = mouldId;
            return JobApi.CreateAsync(client, job);
        }

        public async Task<JsonObject> SwitchAsync(bool enabled)
        {
            using var response = await client.PutAsJsonAsync($"/api/job-queues/{deviceId}", new { enabled });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        }

        public async Task<JsonNode> QueueAsync() =>
            (await client.GetFromJsonAsync<JsonArray>("/api/job-queues"))!.Single(q => q!["deviceId"]!.GetValue<Guid>() == deviceId)!;

        public Task WaitForRunStateAsync(Guid jobId, JobRunState state) => Eventually.HoldsAsync(
            async _ => (await JobApi.GetAsync(client, jobId))!["runState"]!.GetValue<int>() == (int)state, Deadline, $"the job becomes {state}");

        public Task WaitForCallsAsync(int count) =>
            Eventually.HoldsAsync(() => Calls.Length >= count, Deadline, () => $"{count} calls arrive, got {string.Join(", ", Calls)}");

        public Task NoMoreCallsAsync()
        {
            var count = Calls.Length;
            return Eventually.NeverAsync(() => Calls.Length > count, QuietPeriod, () => $"another call arrived: {string.Join(", ", Calls)}");
        }

        /// <summary>Waits until the queue is off, and asserts its reason and that no further call follows.</summary>
        public async Task AssertEndsAsync(string reason)
        {
            await Eventually.HoldsAsync(async _ => (await QueueAsync())["state"]!.GetValue<int>() == 0, Deadline, "the job queue is switched off");
            Assert.Equal(reason, (await QueueAsync())["reason"]?.GetValue<string>());
            await NoMoreCallsAsync();
        }

        public async Task ChangeQueueAsync(Action<JobQueue> change)
        {
            await using var scope = service.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobDbContext>();
            change((await db.JobQueues.FindAsync(deviceId))!);
            await db.SaveChangesAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await device.DisposeAsync();
            await connection.DisposeAsync();
            await service.DisposeAsync();
        }
    }

    private async Task<Machine> StartAsync()
    {
        var service = rig.StartService();
        var client = service.CreateClient();
        var connection = await rig.ConnectAsync();
        var deviceId = service.Management.AddDevice(Euromap77Settings);
        service.Management.SetMachineDescription(deviceId, FakeManagementService.DiscoveryResult(deviceId, "IMM_A"));
        var device = await FakeDeviceService.StartAsync(connection, deviceId);
        device.Reply = GoodReply;
        return new Machine(service, connection, client, deviceId, device);
    }

    /// <summary>A machine whose queue runs its first job, "a", with "b" as its next one.</summary>
    private async Task<(Machine Machine, Guid A, Guid B)> StartRunningAsync()
    {
        var machine = await StartAsync();
        var a = await machine.AddJobAsync("a", "06:00");
        var b = await machine.AddJobAsync("b", "22:00");
        machine.Report(Finished, "old");
        await machine.SwitchAsync(true);
        await machine.WaitForCallsAsync(3);
        machine.Report(InProduction, "a");
        await machine.WaitForRunStateAsync(a, JobRunState.Running);
        return (machine, a, b);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-15.1")]
    [Trait("Requirement", "FDS-JOB-15.2")]
    [Trait("Requirement", "FDS-JOB-15.5")]
    [Trait("Requirement", "FDS-JOB-16.1")]
    [Trait("Requirement", "FDS-JOB-16.2")]
    [Trait("Requirement", "FDS-JOB-16.6")]
    [Trait("Requirement", "FDS-JOB-16.7")]
    [Trait("Requirement", "FDS-JOB-16.8")]
    [Trait("Requirement", "FDS-JOB-17.7")]
    [Trait("Requirement", "SDS-JOB-183")]
    [Trait("Requirement", "SDS-JOB-186")]
    [Trait("Requirement", "SDS-JOB-188")]
    [Trait("Requirement", "SDS-JOB-190")]
    [Trait("Requirement", "SDS-JOB-192")]
    [Trait("Requirement", "SDS-JOB-194")]
    [Trait("Requirement", "SDS-JOB-195")]
    [Trait("Requirement", "SDS-JOB-197")]
    [Trait("Requirement", "SDS-JOB-206")]
    public async Task Jobs_of_today_run_one_after_another_in_planned_order_until_all_are_done()
    {
        await using var machine = await StartAsync();
        var late = await machine.AddJobAsync("late", "23:59");
        var early = await machine.AddJobAsync("early", "00:00");
        await JobApi.CreateAsync(machine.Client, JobApi.NewJob(machine.DeviceId, Today.AddDays(1), "tomorrow", "00:00"));
        machine.Report(InProduction, "old");

        await machine.SwitchAsync(true);
        await machine.NoMoreCallsAsync();
        Assert.Empty(machine.Calls);

        machine.Report(Finished, "old");
        await machine.WaitForCallsAsync(3);
        Assert.Equal(StartCalls, machine.Calls);
        Assert.Equal(["ActiveJob", "ActiveJobValues", "ActiveJobValues"], machine.Device.Requests.Select(r => r.Body["objectPath"]!.GetValue<string>().Split('#')[^1]));
        Assert.All(machine.Device.Requests, r => Assert.Equal("IMM_A", r.Body["interfaceName"]!.GetValue<string>()));
        // The old status stays until the machine reports the new job.
        await machine.NoMoreCallsAsync();
        machine.Report(InProduction, "early");
        await machine.WaitForRunStateAsync(early, JobRunState.Running);
        Assert.Equal(early, (await machine.QueueAsync())["currentJobId"]!.GetValue<Guid>());
        Assert.Equal((int)JobSendState.Sent, (await JobApi.GetAsync(machine.Client, early))!["sendState"]!.GetValue<int>());

        machine.Report(Finished, "early");
        await machine.WaitForCallsAsync(6);
        await machine.WaitForRunStateAsync(early, JobRunState.Finished);
        machine.Report(InProduction, "late");
        await machine.WaitForRunStateAsync(late, JobRunState.Running);
        machine.Report(Finished, "late");

        await machine.AssertEndsAsync(JobQueueStepper.AllDoneReason);
        await machine.WaitForRunStateAsync(late, JobRunState.Finished);
        Assert.Equal(["early", "late"], machine.DataNames);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-16.3")]
    [Trait("Requirement", "FDS-JOB-16.4")]
    [Trait("Requirement", "SDS-JOB-187")]
    [Trait("Requirement", "SDS-JOB-195")]
    [Trait("Requirement", "SDS-JOB-206")]
    public async Task Job_with_another_mould_starts_only_after_the_user_confirms()
    {
        await using var machine = await StartAsync();
        await machine.AddJobAsync("other mould", "06:00", "M-2");
        machine.Report(Finished, "old");
        await machine.SwitchAsync(true);

        await Eventually.HoldsAsync(async _ => (await machine.QueueAsync())["state"]!.GetValue<int>() == 2, Deadline, "the job queue waits");
        Assert.Contains("needs mould \"M-2\"", (await machine.QueueAsync())["reason"]!.GetValue<string>(), StringComparison.Ordinal);
        await machine.NoMoreCallsAsync();
        Assert.Empty(machine.Calls);

        using var confirmed = await machine.Client.PostAsync($"/api/job-queues/{machine.DeviceId}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        await machine.WaitForCallsAsync(3);
        using var again = await machine.Client.PostAsync($"/api/job-queues/{machine.DeviceId}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-16.5")]
    [Trait("Requirement", "SDS-JOB-194")]
    [Trait("Requirement", "SDS-JOB-206")]
    public async Task Job_that_the_machine_already_produces_is_taken_over_and_not_started_again()
    {
        await using var machine = await StartAsync();
        var a = await machine.AddJobAsync("a", "06:00");
        await machine.AddJobAsync("b", "07:00");
        machine.Report(InProduction, "a");
        await machine.SwitchAsync(true);
        await machine.WaitForRunStateAsync(a, JobRunState.Running);

        machine.Report(Finished, "a");

        await machine.WaitForCallsAsync(3);
        Assert.Equal(["b"], machine.DataNames);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-15.3")]
    [Trait("Requirement", "FDS-JOB-15.6")]
    [Trait("Requirement", "SDS-JOB-186")]
    [Trait("Requirement", "SDS-JOB-193")]
    [Trait("Requirement", "SDS-JOB-206")]
    public async Task Queue_switched_off_by_the_user_starts_nothing_and_leaves_the_machine_alone()
    {
        var (machine, a, _) = await StartRunningAsync();
        await using var __ = machine;

        await machine.SwitchAsync(false);
        machine.Report(Finished, "a");

        await machine.NoMoreCallsAsync();
        Assert.Equal(StartCalls, machine.Calls);
        await machine.WaitForRunStateAsync(a, JobRunState.Stopped);
        Assert.Null((await machine.QueueAsync())["reason"]);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-15.4")]
    [Trait("Requirement", "SDS-JOB-184")]
    [Trait("Requirement", "SDS-JOB-185")]
    [Trait("Requirement", "SDS-JOB-196")]
    [Trait("Requirement", "SDS-JOB-206")]
    public async Task Restarted_service_follows_the_running_job_and_does_not_start_it_twice()
    {
        var (machine, a, _) = await StartRunningAsync();
        await using var __ = machine;
        // The queue is off while the second service starts, so only that one works on it.
        await machine.ChangeQueueAsync(q => q.State = JobQueueState.Off);
        await using var restarted = new JobServiceFactory(rig.ConnectionString, machine.Service.Management, rig.BrokerUri);
        restarted.Tags.Report(machine.DeviceId, InProduction, "a");
        machine.Service.Tags.Unreachable = true;
        var client = restarted.CreateClient();
        await machine.ChangeQueueAsync(q => q.State = JobQueueState.On);

        await machine.NoMoreCallsAsync();
        Assert.Equal(StartCalls, machine.Calls);
        restarted.Tags.Report(machine.DeviceId, Finished, "a");

        await machine.WaitForCallsAsync(6);
        Assert.Equal(["a", "b"], machine.DataNames);
        Assert.Equal((int)JobRunState.Finished, (await JobApi.GetAsync(client, a))!["runState"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(Interrupted, "a", "The machine reports the status Job interrupted")]
    [InlineData(InProduction, "x", "The machine runs another job: x")]
    [Trait("Requirement", "FDS-JOB-17.3")]
    [Trait("Requirement", "FDS-JOB-17.4")]
    [Trait("Requirement", "FDS-JOB-17.5")]
    [Trait("Requirement", "SDS-JOB-199")]
    [Trait("Requirement", "SDS-JOB-207")]
    public async Task Interrupted_or_replaced_job_ends_the_queue(int status, string jobName, string reason)
    {
        var (machine, a, b) = await StartRunningAsync();
        await using var _ = machine;

        machine.Report(status, jobName);

        await machine.AssertEndsAsync(reason);
        await machine.WaitForRunStateAsync(a, JobRunState.Stopped);
        await machine.WaitForRunStateAsync(b, JobRunState.NotRun);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-17.1")]
    [Trait("Requirement", "FDS-JOB-17.6")]
    [Trait("Requirement", "SDS-JOB-198")]
    [Trait("Requirement", "SDS-JOB-199")]
    [Trait("Requirement", "SDS-JOB-207")]
    public async Task Failed_start_call_ends_the_queue_without_the_next_call_or_a_retry()
    {
        await using var machine = await StartAsync();
        var a = await machine.AddJobAsync("a", "06:00");
        machine.Report(Finished, "old");
        machine.Device.Reply = BadReply;

        await machine.SwitchAsync(true);

        await machine.AssertEndsAsync("SetCyclicJobData failed: Bad status 0x80000000");
        Assert.Equal(["SetCyclicJobData"], machine.Calls);
        await machine.WaitForRunStateAsync(a, JobRunState.NotRun);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-17.2")]
    [Trait("Requirement", "FDS-JOB-17.6")]
    [Trait("Requirement", "SDS-JOB-196")]
    [Trait("Requirement", "SDS-JOB-199")]
    [Trait("Requirement", "SDS-JOB-207")]
    public async Task Job_that_does_not_get_in_production_within_30_s_ends_the_queue()
    {
        await using var machine = await StartAsync();
        var a = await machine.AddJobAsync("a", "06:00");
        machine.Report(Finished, "old");
        await machine.SwitchAsync(true);
        await machine.WaitForCallsAsync(3);
        await machine.NoMoreCallsAsync();
        Assert.Equal(1, (await machine.QueueAsync())["state"]!.GetValue<int>());

        await machine.ChangeQueueAsync(q => q.StartedAt = DateTime.UtcNow.AddSeconds(-31));

        await machine.AssertEndsAsync(JobQueueStepper.NotStartedReason);
        await machine.WaitForRunStateAsync(a, JobRunState.NotRun);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-17.8")]
    [Trait("Requirement", "SDS-JOB-195")]
    [Trait("Requirement", "SDS-JOB-207")]
    public async Task Queue_of_yesterday_starts_no_further_job()
    {
        var (machine, _, _) = await StartRunningAsync();
        await using var __ = machine;
        await machine.ChangeQueueAsync(q => q.Day = Today.AddDays(-1));

        machine.Report(Finished, "a");

        await machine.AssertEndsAsync(JobQueueStepper.DayOverReason);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-17.9")]
    [Trait("Requirement", "SDS-JOB-189")]
    [Trait("Requirement", "SDS-JOB-191")]
    [Trait("Requirement", "SDS-JOB-201")]
    [Trait("Requirement", "SDS-JOB-207")]
    public async Task Queue_waits_while_the_machine_status_cannot_be_read()
    {
        await using var machine = await StartAsync();
        await machine.AddJobAsync("a", "06:00");
        machine.Report(Finished, "old");
        machine.Service.Tags.Quality = 1;
        await machine.SwitchAsync(true);
        await machine.NoMoreCallsAsync();
        machine.Service.Tags.Unreachable = true;
        machine.Service.Tags.Quality = 0;
        await machine.NoMoreCallsAsync();
        Assert.Empty(machine.Calls);
        Assert.Equal(1, (await machine.QueueAsync())["state"]!.GetValue<int>());

        machine.Service.Tags.Unreachable = false;

        await machine.WaitForCallsAsync(3);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-17.10")]
    [Trait("Requirement", "SDS-JOB-190")]
    [Trait("Requirement", "SDS-JOB-207")]
    public async Task Missing_tag_ends_the_queue()
    {
        await using var machine = await StartAsync();
        await machine.AddJobAsync("a", "06:00");
        machine.Report(Finished, "old");
        machine.Service.Tags.MissingTag = "MouldId";

        await machine.SwitchAsync(true);

        await machine.AssertEndsAsync("No tag for MouldId");
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-16.9")]
    [Trait("Requirement", "SDS-JOB-190")]
    [Trait("Requirement", "SDS-JOB-206")]
    public async Task Device_without_the_profile_ends_the_queue()
    {
        await using var service = rig.StartService();
        var client = service.CreateClient();
        await using var connection = await rig.ConnectAsync();
        var deviceId = service.Management.AddDevice();
        await using var device = await FakeDeviceService.StartAsync(connection, deviceId);
        var machine = new Machine(service, connection, client, deviceId, device);

        await machine.SwitchAsync(true);

        await machine.AssertEndsAsync(JobSender.NotEuromap77Reason);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-17.11")]
    [Trait("Requirement", "SDS-JOB-199")]
    [Trait("Requirement", "SDS-JOB-207")]
    public async Task Deleted_running_job_ends_the_queue()
    {
        var (machine, a, _) = await StartRunningAsync();
        await using var __ = machine;

        using var deleted = await machine.Client.DeleteAsync($"{JobApi.Jobs}/{a}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await machine.AssertEndsAsync(JobQueueStepper.JobDeletedReason);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-17.12")]
    [Trait("Requirement", "SDS-JOB-200")]
    [Trait("Requirement", "SDS-JOB-207")]
    public async Task Error_in_a_step_ends_the_queue_with_the_error()
    {
        await using var machine = await StartAsync();
        var a = await machine.AddJobAsync("a", "06:00");
        machine.Report(Finished, "old");
        machine.Device.Reply = """{ "result": 9, "statusCode": null, "reason": null, "outputs": null }""";

        await machine.SwitchAsync(true);

        await Eventually.HoldsAsync(async _ => (await machine.QueueAsync())["state"]!.GetValue<int>() == 0, Deadline, "the job queue is switched off");
        Assert.StartsWith("Error: ", (await machine.QueueAsync())["reason"]!.GetValue<string>(), StringComparison.Ordinal);
        await machine.NoMoreCallsAsync();
        await machine.WaitForRunStateAsync(a, JobRunState.NotRun);
    }
}
