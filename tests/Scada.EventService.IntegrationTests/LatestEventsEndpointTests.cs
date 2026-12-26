using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Scada.EventService.IntegrationTests.Rig;
using Scada.EventStore;

namespace Scada.EventService.IntegrationTests;

/// <summary>
/// The latest records endpoint of the EventService.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class LatestEventsEndpointTests(PostgresFixture postgres)
{
    private const string LatestPath = "/api/events/latest";

    /// <summary>The EventService in memory, on the given Event store.</summary>
    private sealed class EventServiceFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
            => builder.UseSetting("ConnectionStrings:EventStore", connectionString);
    }

    /// <summary>A device time in the current UTC month, so the host's maintenance pass on the system clock keeps its partition.</summary>
    private static DateTimeOffset BaseTime()
    {
        var now = TimeProvider.System.GetUtcNow();
        return new DateTimeOffset(now.Year, now.Month, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private static async Task<JsonElement> GetLatestAsync(TestDatabase database, string query = "")
    {
        await using var factory = new EventServiceFactory(database.ConnectionString);
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(LatestPath + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    // SDS-EVT-54 — Order by device time, then insert order, latest first
    [Fact]
    [Trait("Requirement", "FDS-EVT-04.1")]
    [Trait("Requirement", "FDS-EVT-04.3")]
    [Trait("Requirement", "SDS-EVT-48")]
    [Trait("Requirement", "SDS-EVT-66")]
    [Trait("Requirement", "SDS-EVT-50")]
    [Trait("Requirement", "SDS-EVT-51")]
    [Trait("Requirement", "SDS-EVT-54")]
    public async Task Records_are_returned_by_device_time_then_receipt_order_latest_first()
    {
        var baseTime = BaseTime();
        await using var database = await TestDatabase.CreateAsync(postgres, baseTime);
        var deviceA = Guid.NewGuid();
        var deviceB = Guid.NewGuid();
        var early = Records.Event(deviceA, baseTime, "early", "early");
        var equalFirst = Records.Event(deviceA, baseTime.AddSeconds(10), "equal-1", "equal-1");
        var equalSecond = Records.Event(deviceB, baseTime.AddSeconds(10), "equal-2", "equal-2");
        var late = Records.Event(deviceB, baseTime.AddSeconds(20), "late", "late");
        await database.Writer().WriteAsync([equalFirst, late], CancellationToken.None);
        await database.Writer().WriteAsync([early, equalSecond], CancellationToken.None);

        var answer = await GetLatestAsync(database);

        var messages = answer.EnumerateArray().Select(e => e.GetProperty("message").GetString()!).ToList();
        Assert.Equal(["late", "equal-2", "equal-1", "early"], messages);
    }

    // SDS-EVT-55 — 101 records, the 100 latest returned
    [Fact]
    [Trait("Requirement", "FDS-EVT-04.1")]
    [Trait("Requirement", "SDS-EVT-50")]
    [Trait("Requirement", "SDS-EVT-55")]
    public async Task Only_the_100_records_with_the_latest_device_time_are_returned()
    {
        var baseTime = BaseTime();
        await using var database = await TestDatabase.CreateAsync(postgres, baseTime);
        var deviceId = Guid.NewGuid();
        var records = new List<EventRecord>();
        for (var i = 100; i >= 0; i--)
        {
            records.Add(Records.Event(deviceId, baseTime.AddSeconds(i), $"evt-{i}", $"evt-{i}"));
        }

        await database.Writer().WriteAsync(records, CancellationToken.None);

        var answer = await GetLatestAsync(database);

        var messages = answer.EnumerateArray().Select(e => e.GetProperty("message").GetString()!).ToList();
        var expected = Enumerable.Range(1, 100).Reverse().Select(i => $"evt-{i}").ToList();
        Assert.Equal(expected, messages);
    }

    // SDS-EVT-71 — Seven camelCase fields, message null when absent
    [Fact]
    [Trait("Requirement", "FDS-EVT-04.7")]
    [Trait("Requirement", "SDS-EVT-69")]
    [Trait("Requirement", "SDS-EVT-71")]
    public async Task Record_is_returned_with_its_seven_fields()
    {
        var baseTime = BaseTime();
        await using var database = await TestDatabase.CreateAsync(postgres, baseTime);
        var deviceId = Guid.NewGuid();
        var deviceTime = baseTime.AddMilliseconds(123);
        var record = new EventRecord(deviceId, EventKind.Device, "evt-1", "nsu=urn:x;i=7", "AlarmType", deviceTime, 700, null, null, null, true);
        await database.Writer().WriteAsync([record], CancellationToken.None);

        var answer = await GetLatestAsync(database);

        var item = Assert.Single(answer.EnumerateArray());
        Assert.Equal(
            ["deviceId", "deviceTime", "severity", "eventTypeName", "message", "isAlarm", "eventId"],
            item.EnumerateObject().Select(p => p.Name).ToList());
        Assert.Equal(deviceId, item.GetProperty("deviceId").GetGuid());
        Assert.Equal(deviceTime, item.GetProperty("deviceTime").GetDateTimeOffset());
        Assert.Equal(700, item.GetProperty("severity").GetInt16());
        Assert.Equal("AlarmType", item.GetProperty("eventTypeName").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("message").ValueKind);
        Assert.True(item.GetProperty("isAlarm").GetBoolean());
        Assert.Equal("evt-1", item.GetProperty("eventId").GetString());
    }

    // SDS-EVT-72 — Filters by device, event type, and limit
    [Fact]
    [Trait("Requirement", "FDS-EVT-04.4")]
    [Trait("Requirement", "FDS-EVT-04.5")]
    [Trait("Requirement", "FDS-EVT-04.6")]
    [Trait("Requirement", "SDS-EVT-66")]
    [Trait("Requirement", "SDS-EVT-68")]
    [Trait("Requirement", "SDS-EVT-72")]
    public async Task Records_are_limited_to_the_asked_device_event_type_and_number()
    {
        var baseTime = BaseTime();
        await using var database = await TestDatabase.CreateAsync(postgres, baseTime);
        var deviceA = Guid.NewGuid();
        var deviceB = Guid.NewGuid();
        await database.Writer().WriteAsync(
        [
            Records.Event(deviceA, baseTime, "a1", "a1"),
            Records.Event(deviceA, baseTime.AddSeconds(1), "a2", "a2") with { EventTypeName = "RequestType" },
            Records.Event(deviceA, baseTime.AddSeconds(2), "a3", "a3"),
            Records.Event(deviceB, baseTime.AddSeconds(3), "b1", "b1") with { EventTypeName = "RequestType" },
        ], CancellationToken.None);

        async Task<List<string>> MessagesAsync(string query)
            => (await GetLatestAsync(database, query)).EnumerateArray().Select(e => e.GetProperty("message").GetString()!).ToList();

        Assert.Equal(["a3", "a2", "a1"], await MessagesAsync($"?deviceId={deviceA}"));
        Assert.Equal(["a3", "a2"], await MessagesAsync($"?deviceId={deviceA}&limit=2"));
        Assert.Equal(["b1", "a2"], await MessagesAsync("?eventTypeName=RequestType"));
        Assert.Equal(["a2"], await MessagesAsync($"?deviceId={deviceA}&eventTypeName=RequestType"));
        Assert.Equal(["b1"], await MessagesAsync("?limit=1"));
        Assert.Empty(await MessagesAsync($"?deviceId={Guid.NewGuid()}"));
    }

    // SDS-EVT-72 — Limit and device id that are not valid answer 400
    [Theory]
    [InlineData("?limit=0")]
    [InlineData("?limit=101")]
    [InlineData("?limit=x")]
    [InlineData("?deviceId=x")]
    [Trait("Requirement", "FDS-EVT-04.6")]
    [Trait("Requirement", "SDS-EVT-68")]
    [Trait("Requirement", "SDS-EVT-72")]
    public async Task Invalid_parameter_answers_HTTP_400(string query)
    {
        await using var database = await TestDatabase.CreateAsync(postgres, BaseTime());
        await using var factory = new EventServiceFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(LatestPath + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // SDS-EVT-73 — CORS headers for the allowed origin only
    [Theory]
    [InlineData("http://ui.test", true)]
    [InlineData("http://other.test", false)]
    [Trait("Requirement", "FDS-EVT-04.1")]
    [Trait("Requirement", "SDS-EVT-70")]
    [Trait("Requirement", "SDS-EVT-73")]
    public async Task Only_the_configured_origin_may_read_the_answer(string origin, bool allowed)
    {
        await using var database = await TestDatabase.CreateAsync(postgres, BaseTime());
        await using var factory = new EventServiceFactory(database.ConnectionString);
        using var client = factory.WithWebHostBuilder(b => b.UseSetting("Cors:AllowedOrigins:0", "http://ui.test")).CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestPath);
        request.Headers.Add("Origin", origin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    // SDS-EVT-59 — Database failure answers HTTP 500
    [Fact]
    [Trait("Requirement", "FDS-EVT-04.1")]
    [Trait("Requirement", "SDS-EVT-53")]
    [Trait("Requirement", "SDS-EVT-59")]
    public async Task Database_failure_answers_HTTP_500()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, BaseTime());
        await using var factory = new EventServiceFactory(database.ConnectionString);
        using var client = factory.CreateClient();
        await database.ExecuteAsync("DROP TABLE events");

        using var response = await client.GetAsync(LatestPath);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }
}
