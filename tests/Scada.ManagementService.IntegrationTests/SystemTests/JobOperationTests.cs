using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Scada.ManagementService.IntegrationTests.Rig;
using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// Job create, read, list by day, change, and delete through the HTTP interface, on a PostgreSQL container.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "System")]
public sealed class JobOperationTests(PostgresFixture postgres)
{
    private static readonly DateTime SentTime = new(2026, 12, 24, 8, 30, 15, 123, DateTimeKind.Utc);

    [Fact]
    [Trait("Requirement", "FDS-JOB-02.1")]
    [Trait("Requirement", "FDS-JOB-02.2")]
    [Trait("Requirement", "FDS-JOB-02.3")]
    [Trait("Requirement", "SDS-JOB-95")]
    [Trait("Requirement", "SDS-JOB-01")]
    [Trait("Requirement", "SDS-JOB-02")]
    [Trait("Requirement", "SDS-JOB-03")]
    [Trait("Requirement", "SDS-JOB-21")]
    [Trait("Requirement", "SDS-JOB-26")]
    public async Task Create_stores_the_job_as_not_sent_and_returns_201_with_the_job()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = JobApi.NewJob(deviceId, JobApi.UniqueDay());

        using var response = await JobApi.PostAsync(client, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        var id = JobApi.Id(created);
        Assert.Equal($"/api/jobs/{id}", response.Headers.Location?.OriginalString);
        Assert.True(JsonNode.DeepEquals(body, JobApi.Items(created)));
        Assert.Equal(0, created["sendState"]!.GetValue<int>());
        Assert.Null(created["sentAt"]);
        Assert.Null(created["sendFailureReason"]);
        var stored = (await JobApi.GetAsync(client, id))!;
        Assert.True(JsonNode.DeepEquals(created, stored));
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.1")]
    [Trait("Requirement", "SDS-JOB-95")]
    [Trait("Requirement", "SDS-JOB-25")]
    public async Task Read_returns_the_job_data_and_the_send_state()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = JobApi.NewJob(deviceId, JobApi.UniqueDay());
        var id = await JobApi.CreateAsync(client, body);
        await JobApi.SetSendStateAsync(service, id, JobSendState.SendFailed, SentTime, "no reply in time");

        var stored = (await JobApi.GetAsync(client, id))!;

        Assert.True(JsonNode.DeepEquals(body, JobApi.Items(stored)));
        Assert.Equal(2, stored["sendState"]!.GetValue<int>());
        Assert.Equal(SentTime, stored["sentAt"]!.GetValue<DateTime>().ToUniversalTime());
        Assert.Equal("no reply in time", stored["sendFailureReason"]!.GetValue<string>());
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.4")]
    [Trait("Requirement", "SDS-JOB-31")]
    public async Task Read_of_a_missing_job_returns_404_job_not_found()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();

        using var response = await client.GetAsync($"{JobApi.Jobs}/{Guid.NewGuid()}");

        await AssertJobNotFoundAsync(response);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.2")]
    [Trait("Requirement", "FDS-JOB-05.3")]
    [Trait("Requirement", "SDS-JOB-95")]
    [Trait("Requirement", "SDS-JOB-23")]
    public async Task List_by_day_returns_every_job_of_that_day_for_all_devices_ordered_by_name()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceA = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var deviceB = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var day = JobApi.UniqueDay();
        var b = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, day, "b-job"));
        var upper = await JobApi.CreateAsync(client, JobApi.NewJob(deviceB, day, "Z-job"));
        var a = await JobApi.CreateAsync(client, JobApi.NewJob(deviceB, day, "a-job"));
        await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, day.AddDays(1), "a-other-day"));
        await JobApi.SetSendStateAsync(service, b, JobSendState.Sent, SentTime, null);

        var list = await JobApi.ListAsync(client, day);

        Assert.Equal([upper, a, b], list.Select(j => JobApi.Id(j!)).ToList());
        var sent = list[2]!.AsObject();
        Assert.Equal(1, sent["sendState"]!.GetValue<int>());
        Assert.Equal(SentTime, sent["sentAt"]!.GetValue<DateTime>().ToUniversalTime());
        Assert.True(JsonNode.DeepEquals(JobApi.NewJob(deviceA, day, "b-job")["material"], sent["material"]));
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-05.2")]
    [Trait("Requirement", "SDS-JOB-24")]
    [InlineData("")]
    [InlineData("?day=")]
    [InlineData("?day=2026-13-01")]
    [InlineData("?day=24.12.2026")]
    public async Task List_without_a_valid_day_returns_422_on_item_day(string query)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();

        using var response = await client.GetAsync($"{JobApi.Jobs}{query}");

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["day"], errors.Select(e => e.Key).ToList());
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.5")]
    [Trait("Requirement", "SDS-JOB-95")]
    [Trait("Requirement", "SDS-JOB-04")]
    [Trait("Requirement", "SDS-JOB-07")]
    [Trait("Requirement", "SDS-JOB-08")]
    public async Task Jobs_are_returned_unchanged_after_a_restart()
    {
        var day = JobApi.UniqueDay();
        JsonObject created;
        Guid deletedId;
        await using (var before = postgres.StartService())
        {
            var client = before.CreateClient();
            var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
            var id = await JobApi.CreateAsync(client, JobApi.NewJob(deviceId, day));
            await JobApi.SetSendStateAsync(before, id, JobSendState.Sent, SentTime, null);
            created = (await JobApi.GetAsync(client, id))!;
            deletedId = await JobApi.CreateAsync(client, JobApi.NewJob(deviceId, day));
            using var delete = await client.DeleteAsync($"{JobApi.Jobs}/{deletedId}");
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        await using var after = postgres.StartService();
        var restarted = after.CreateClient();

        Assert.True(JsonNode.DeepEquals(created, await JobApi.GetAsync(restarted, JobApi.Id(created))));
        Assert.Null(await JobApi.GetAsync(restarted, deletedId));
        Assert.Single(await JobApi.ListAsync(restarted, day));
    }

    public static TheoryData<string, string> Rejections => new()
    {
        { "jobName", "missing" },
        { "jobName", "null" },
        { "jobName", "\"\"" },
        { "nominalParts", "missing" },
        { "nominalParts", "null" },
        { "nominalParts", "-1" },
        { "nominalParts", "1.5" },
        { "nominalParts", "\"10\"" },
        { "nominalParts", "9223372036854775808" },
        { "nominalBoxParts", "-1" },
        { "nominalBoxParts", "2.5" },
        { "numCavities", "-1" },
        { "numCavities", "3000000000" },
        { "expectedCycleTime", "-0.1" },
        { "expectedCycleTime", "\"12\"" },
        { "deviceId", "missing" },
        { "deviceId", "null" },
        { "deviceId", "\"not-a-guid\"" },
        { "plannedDay", "missing" },
        { "plannedDay", "null" },
        { "plannedDay", "\"2026-02-30\"" },
        { "plannedDay", "\"24.12.2026\"" },
        { "continueAtJobEnd", "1" },
        { "material", "5" },
    };

    [Theory]
    [Trait("Requirement", "FDS-JOB-02.4")]
    [Trait("Requirement", "FDS-JOB-02.5")]
    [Trait("Requirement", "FDS-JOB-02.6")]
    [Trait("Requirement", "FDS-JOB-02.7")]
    [Trait("Requirement", "SDS-JOB-96")]
    [Trait("Requirement", "SDS-JOB-11")]
    [Trait("Requirement", "SDS-JOB-12")]
    [Trait("Requirement", "SDS-JOB-13")]
    [Trait("Requirement", "SDS-JOB-14")]
    [Trait("Requirement", "SDS-JOB-15")]
    [Trait("Requirement", "SDS-JOB-16")]
    [Trait("Requirement", "SDS-JOB-27")]
    [MemberData(nameof(Rejections))]
    public async Task Create_with_a_faulty_item_returns_422_naming_it_and_stores_nothing(string item, string value)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var day = JobApi.UniqueDay();
        var body = JobApi.NewJob(deviceId, day);
        if (value == "missing")
        {
            body.Remove(item);
        }
        else
        {
            body[item] = JsonNode.Parse(value);
        }

        using var response = await JobApi.PostAsync(client, body);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal([item], errors.Select(e => e.Key).ToList());
        Assert.Empty(await JobApi.ListAsync(client, day));
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-02.6")]
    [Trait("Requirement", "SDS-JOB-13")]
    [Trait("Requirement", "SDS-JOB-14")]
    [InlineData("nominalParts", "9223372036854775807")]
    [InlineData("nominalBoxParts", "0")]
    [InlineData("expectedCycleTime", "0")]
    [InlineData("numCavities", "0")]
    [InlineData("numCavities", "2147483647")]
    public async Task Create_with_a_number_at_its_bound_returns_201_and_stores_it(string item, string value)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = JobApi.NewJob(deviceId, JobApi.UniqueDay());
        body[item] = JsonNode.Parse(value);

        using var response = await JobApi.PostAsync(client, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var stored = (await JobApi.GetAsync(client, JobApi.Id((await response.Content.ReadFromJsonAsync<JsonObject>())!)))!;
        Assert.Equal(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), stored[item]!.GetValue<decimal>());
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-02.8")]
    [Trait("Requirement", "SDS-JOB-96")]
    [Trait("Requirement", "SDS-JOB-17")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_for_an_unknown_or_deleted_device_returns_422_device_unknown(bool archived)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = Guid.NewGuid();
        if (archived)
        {
            deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
            using var delete = await client.DeleteAsync($"{DeviceApi.Devices}/{deviceId}");
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        var day = JobApi.UniqueDay();

        using var response = await JobApi.PostAsync(client, JobApi.NewJob(deviceId, day));

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["The device is unknown."], errors["deviceId"]!.AsArray().Select(m => m!.GetValue<string>()).ToList());
        Assert.Empty(await JobApi.ListAsync(client, day));
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-02.4")]
    [Trait("Requirement", "FDS-JOB-02.5")]
    [Trait("Requirement", "FDS-JOB-02.6")]
    [Trait("Requirement", "FDS-JOB-02.7")]
    [Trait("Requirement", "FDS-JOB-02.8")]
    [Trait("Requirement", "SDS-JOB-96")]
    [Trait("Requirement", "SDS-JOB-18")]
    public async Task One_rejection_names_every_faulty_item()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var body = new JsonObject
        {
            ["deviceId"] = Guid.NewGuid().ToString(),
            ["nominalBoxParts"] = -1,
            ["numCavities"] = 1.5,
            ["expectedCycleTime"] = -1,
        };

        using var response = await JobApi.PostAsync(client, body);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(
            ["deviceId", "expectedCycleTime", "jobName", "nominalBoxParts", "nominalParts", "numCavities", "plannedDay"],
            errors.Select(e => e.Key).Order(StringComparer.Ordinal).ToList());
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-01.11")]
    [Trait("Requirement", "FDS-JOB-01.12")]
    [Trait("Requirement", "SDS-JOB-96")]
    [Trait("Requirement", "SDS-JOB-19")]
    [Trait("Requirement", "SDS-JOB-20")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Omitted_or_null_optional_items_are_stored_as_empty_text_0_and_false(bool asNull)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var day = JobApi.UniqueDay();
        var body = new JsonObject
        {
            ["deviceId"] = deviceId.ToString(),
            ["plannedDay"] = JobApi.Day(day),
            ["jobName"] = "Minimal",
            ["nominalParts"] = 0,
        };
        string[] optional =
        [
            "jobDescription", "customerName", "productionDatasetName", "productionDatasetDescription", "material",
            "productName", "productDescription", "continueAtJobEnd", "nominalBoxParts", "expectedCycleTime", "mouldId",
            "numCavities",
        ];
        if (asNull)
        {
            foreach (var item in optional)
            {
                body[item] = null;
            }
        }

        var id = await JobApi.CreateAsync(client, body);

        var stored = (await JobApi.GetAsync(client, id))!;
        foreach (var item in new[] { "jobDescription", "customerName", "productionDatasetName", "productionDatasetDescription", "material", "productName", "productDescription", "mouldId" })
        {
            Assert.Equal(string.Empty, stored[item]!.GetValue<string>());
        }

        Assert.False(stored["continueAtJobEnd"]!.GetValue<bool>());
        Assert.Equal(0, stored["nominalBoxParts"]!.GetValue<long>());
        Assert.Equal(0, stored["expectedCycleTime"]!.GetValue<double>());
        Assert.Equal(0, stored["numCavities"]!.GetValue<int>());
        Assert.Equal(0, stored["nominalParts"]!.GetValue<long>());
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-03.1")]
    [Trait("Requirement", "FDS-JOB-03.2")]
    [Trait("Requirement", "FDS-JOB-03.3")]
    [Trait("Requirement", "SDS-JOB-97")]
    [Trait("Requirement", "SDS-JOB-28")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Change_stores_the_new_job_data_and_keeps_the_send_state(int sendState)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceA = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var deviceB = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var id = await JobApi.CreateAsync(client, JobApi.NewJob(deviceA, JobApi.UniqueDay()));
        var state = (JobSendState)sendState;
        DateTime? sentAt = state == JobSendState.NotSent ? null : SentTime;
        var reason = state == JobSendState.SendFailed ? "Rejected by the device" : null;
        await JobApi.SetSendStateAsync(service, id, state, sentAt, reason);
        var changed = JobApi.NewJob(deviceB, JobApi.UniqueDay());
        changed["continueAtJobEnd"] = false;
        changed["nominalParts"] = 7;

        using var response = await JobApi.PutAsync(client, id, changed);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var returned = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        var stored = (await JobApi.GetAsync(client, id))!;
        Assert.True(JsonNode.DeepEquals(returned, stored));
        Assert.Equal(id, JobApi.Id(stored));
        Assert.True(JsonNode.DeepEquals(changed, JobApi.Items(stored)));
        Assert.Equal(sendState, stored["sendState"]!.GetValue<int>());
        Assert.Equal(sentAt, stored["sentAt"]?.GetValue<DateTime>().ToUniversalTime());
        Assert.Equal(reason, stored["sendFailureReason"]?.GetValue<string>());
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-03.4")]
    [Trait("Requirement", "SDS-JOB-97")]
    [Trait("Requirement", "SDS-JOB-17")]
    [Trait("Requirement", "SDS-JOB-29")]
    public async Task Change_with_faulty_job_data_returns_422_and_keeps_the_job()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var id = await JobApi.CreateAsync(client, JobApi.NewJob(deviceId, JobApi.UniqueDay()));
        var before = (await JobApi.GetAsync(client, id))!;
        var changed = JobApi.NewJob(Guid.NewGuid(), JobApi.UniqueDay());
        changed["jobName"] = string.Empty;
        changed["numCavities"] = -2;

        using var response = await JobApi.PutAsync(client, id, changed);

        var errors = await DeviceApi.AssertConfigurationErrorsAsync(response);
        Assert.Equal(["deviceId", "jobName", "numCavities"], errors.Select(e => e.Key).Order(StringComparer.Ordinal).ToList());
        Assert.True(JsonNode.DeepEquals(before, await JobApi.GetAsync(client, id)));
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-03.5")]
    [Trait("Requirement", "SDS-JOB-97")]
    [Trait("Requirement", "SDS-JOB-31")]
    [Trait("Requirement", "SDS-JOB-32")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Change_of_a_missing_job_returns_404_before_reading_the_body(bool validBody)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var body = validBody ? JobApi.NewJob(deviceId, JobApi.UniqueDay()).ToJsonString() : "not json";

        using var response = await client.PutAsync($"{JobApi.Jobs}/{Guid.NewGuid()}", DeviceApi.Json(body));

        await AssertJobNotFoundAsync(response);
    }

    [Theory]
    [Trait("Requirement", "FDS-JOB-04.1")]
    [Trait("Requirement", "FDS-JOB-04.2")]
    [Trait("Requirement", "FDS-JOB-04.3")]
    [Trait("Requirement", "SDS-JOB-98")]
    [Trait("Requirement", "SDS-JOB-30")]
    [Trait("Requirement", "SDS-JOB-31")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Delete_removes_the_job_in_each_send_state_and_a_second_delete_returns_404(int sendState)
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var deviceId = await DeviceApi.CreateAsync(client, DeviceApi.NewDevice());
        var day = JobApi.UniqueDay();
        var id = await JobApi.CreateAsync(client, JobApi.NewJob(deviceId, day));
        var state = (JobSendState)sendState;
        await JobApi.SetSendStateAsync(
            service, id, state, state == JobSendState.NotSent ? null : SentTime, state == JobSendState.SendFailed ? "Rejected" : null);

        using var first = await client.DeleteAsync($"{JobApi.Jobs}/{id}");
        using var second = await client.DeleteAsync($"{JobApi.Jobs}/{id}");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Null(await JobApi.GetAsync(client, id));
        Assert.Empty(await JobApi.ListAsync(client, day));
        await AssertJobNotFoundAsync(second);
    }

    private static async Task AssertJobNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("Job not found", problem["title"]!.GetValue<string>());
    }
}
