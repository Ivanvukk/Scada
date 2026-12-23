using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Scada.AlarmService.IntegrationTests.Rig;

namespace Scada.AlarmService.IntegrationTests;

/// <summary>
/// The AlarmService host and its liveness endpoint.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class HealthEndpointTests(PostgresFixture postgres)
{
    /// <summary>The AlarmService in memory, with the given Alarm store connection string.</summary>
    private sealed class AlarmServiceFactory(string? connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
            => builder.UseSetting("ConnectionStrings:AlarmStore", connectionString ?? "");
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-05.1")]
    [Trait("Requirement", "FDS-ALM-02.1")]
    [Trait("Requirement", "SDS-ALM-01")]
    [Trait("Requirement", "SDS-ALM-02")]
    [Trait("Requirement", "SDS-ALM-03")]
    [Trait("Requirement", "SDS-ALM-05")]
    [Trait("Requirement", "SDS-ALM-21")]
    [Trait("Requirement", "SDS-ALM-22")]
    [Trait("Requirement", "SDS-ALM-28")]
    [Trait("Requirement", "SDS-ALM-55")]
    public async Task Running_host_creates_the_schema_projects_records_and_reports_live()
    {
        await using var database = await TestDatabase.CreateEmptyAsync(postgres);
        await using var factory = new AlarmServiceFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await Eventually.HoldsAsync(
            async () => (await database.PartitionsAsync()).Count == 3,
            () => "three partitions after the first pass of the host");
        var record = Records.Alarm(Guid.NewGuid(), "cond-1", DateTimeOffset.UtcNow);
        await database.Writer().WriteAsync([record], CancellationToken.None);
        await Eventually.HoldsAsync(
            async () => (await database.StateAsync()).Count == 1,
            () => "the alarm state of the written record after a poll of the host");
    }

    [Fact]
    [Trait("Requirement", "FDS-ALM-01.1")]
    [Trait("Requirement", "SDS-ALM-04")]
    public void Host_without_an_Alarm_store_connection_string_fails_at_start()
    {
        using var factory = new AlarmServiceFactory(null);

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("ConnectionStrings:AlarmStore", error.ToString(), StringComparison.Ordinal);
    }
}
