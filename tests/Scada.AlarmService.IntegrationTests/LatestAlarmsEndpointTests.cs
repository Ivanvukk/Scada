using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Scada.AlarmService.IntegrationTests.Rig;

namespace Scada.AlarmService.IntegrationTests;

/// <summary>
/// The latest alarms endpoint of the AlarmService.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class LatestAlarmsEndpointTests(PostgresFixture postgres)
{
    private const string LatestPath = "/api/alarms/latest";

    /// <summary>The AlarmService in memory, on the given Alarm store and with one allowed origin.</summary>
    private sealed class AlarmServiceFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
            => builder.UseSetting("ConnectionStrings:AlarmStore", connectionString).UseSetting("Cors:AllowedOrigins:0", "http://ui.test");
    }

    /// <summary>A device time in the current UTC month, so the host's maintenance pass on the system clock keeps its partition.</summary>
    private static DateTimeOffset BaseTime()
    {
        var now = TimeProvider.System.GetUtcNow();
        return new DateTimeOffset(now.Year, now.Month, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private static async Task<List<JsonElement>> GetAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync(LatestPath + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }

    // SDS-ALM-73 — One device, latest change first, active and inactive, limited
    [Fact]
    [Trait("Requirement", "FDS-ALM-07.1")]
    [Trait("Requirement", "FDS-ALM-07.2")]
    [Trait("Requirement", "FDS-ALM-07.3")]
    [Trait("Requirement", "FDS-ALM-07.4")]
    [Trait("Requirement", "SDS-ALM-69")]
    [Trait("Requirement", "SDS-ALM-70")]
    [Trait("Requirement", "SDS-ALM-71")]
    [Trait("Requirement", "SDS-ALM-73")]
    public async Task Alarms_of_the_device_are_returned_with_their_state_latest_change_first()
    {
        var baseTime = BaseTime();
        await using var database = await TestDatabase.CreateAsync(postgres, baseTime);
        await using var factory = new AlarmServiceFactory(database.ConnectionString);
        using var client = factory.CreateClient();
        var device = Guid.NewGuid();
        await database.Writer().WriteAsync(
        [
            Records.Alarm(device, "gone", baseTime, message: "Gone"),
            Records.Alarm(device, "equal-1", baseTime.AddSeconds(5), message: "Equal 1"),
            Records.Alarm(device, "equal-2", baseTime.AddSeconds(5), message: "Equal 2"),
            Records.Alarm(Guid.NewGuid(), "other", baseTime.AddSeconds(8), message: "Other device"),
            Records.Alarm(device, "gone", baseTime.AddSeconds(9), active: false, message: "Gone"),
        ], CancellationToken.None);
        await Eventually.HoldsAsync(async () => (await database.StateAsync()).Count == 4, () => "the alarm state of the four alarms");

        var alarms = await GetAsync(client, $"?deviceId={device}");

        Assert.Equal(["gone", "equal-2", "equal-1"], alarms.Select(a => a.GetProperty("conditionId").GetString()!).ToList());
        Assert.Equal(["deviceId", "conditionId", "active", "severity", "message", "deviceTime"], alarms[0].EnumerateObject().Select(p => p.Name).ToList());
        Assert.Equal(device, alarms[0].GetProperty("deviceId").GetGuid());
        Assert.Equal([false, true, true], alarms.Select(a => a.GetProperty("active").GetBoolean()).ToList());
        Assert.Equal(700, alarms[0].GetProperty("severity").GetInt16());
        Assert.Equal("Gone", alarms[0].GetProperty("message").GetString());
        Assert.Equal(baseTime.AddSeconds(9), alarms[0].GetProperty("deviceTime").GetDateTimeOffset());
        Assert.Equal(["gone", "equal-2"], (await GetAsync(client, $"?deviceId={device}&limit=2")).Select(a => a.GetProperty("conditionId").GetString()!).ToList());
    }

    // SDS-ALM-73 — Missing or invalid parameters answer 400
    [Theory]
    [InlineData("")]
    [InlineData("?deviceId=x")]
    [InlineData("?deviceId=0193a2b4-0000-7000-8000-000000000001&limit=0")]
    [InlineData("?deviceId=0193a2b4-0000-7000-8000-000000000001&limit=101")]
    [Trait("Requirement", "FDS-ALM-07.4")]
    [Trait("Requirement", "SDS-ALM-70")]
    [Trait("Requirement", "SDS-ALM-73")]
    public async Task Invalid_parameter_answers_HTTP_400(string query)
    {
        await using var database = await TestDatabase.CreateAsync(postgres, BaseTime());
        await using var factory = new AlarmServiceFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(LatestPath + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // SDS-ALM-74 — Allowed origin, also on a database failure with HTTP 500
    [Fact]
    [Trait("Requirement", "FDS-ALM-07.1")]
    [Trait("Requirement", "SDS-ALM-70")]
    [Trait("Requirement", "SDS-ALM-72")]
    [Trait("Requirement", "SDS-ALM-74")]
    public async Task Database_failure_answers_HTTP_500_that_the_allowed_origin_can_read()
    {
        await using var database = await TestDatabase.CreateAsync(postgres, BaseTime());
        await using var factory = new AlarmServiceFactory(database.ConnectionString);
        using var client = factory.CreateClient();
        // A renamed column fails only the endpoint, which reads it, and not the projector, which finds no new record.
        await database.ExecuteAsync("ALTER TABLE alarm_state RENAME COLUMN message TO text");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{LatestPath}?deviceId={Guid.NewGuid()}");
        request.Headers.Add("Origin", "http://ui.test");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(["http://ui.test"], response.Headers.GetValues("Access-Control-Allow-Origin"));
    }
}
