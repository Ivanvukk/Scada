using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Scada.EventService.IntegrationTests.Rig;

namespace Scada.EventService.IntegrationTests;

/// <summary>
/// The EventService host and its liveness endpoint.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class HealthEndpointTests(PostgresFixture postgres)
{
    /// <summary>The EventService in memory, with the given Event store connection string.</summary>
    private sealed class EventServiceFactory(string? connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
            => builder.UseSetting("ConnectionStrings:EventStore", connectionString ?? "");
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-03.1")]
    [Trait("Requirement", "SDS-EVT-40")]
    [Trait("Requirement", "SDS-EVT-03")]
    [Trait("Requirement", "SDS-EVT-04")]
    [Trait("Requirement", "SDS-EVT-34")]
    [Trait("Requirement", "SDS-EVT-36")]
    [Trait("Requirement", "SDS-EVT-37")]
    [Trait("Requirement", "SDS-EVT-39")]
    public async Task Running_host_creates_the_schema_and_reports_live()
    {
        await using var database = await TestDatabase.CreateEmptyAsync(postgres);
        await using var factory = new EventServiceFactory(database.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await Eventually.HoldsAsync(
            async () => (await database.PartitionsAsync()).Count == 3,
            () => "three partitions after the first pass of the host");
    }

    [Fact]
    [Trait("Requirement", "FDS-EVT-01.1")]
    [Trait("Requirement", "SDS-EVT-40")]
    public void Host_without_an_Event_store_connection_string_fails_at_start()
    {
        using var factory = new EventServiceFactory(null);

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("ConnectionStrings:EventStore", error.ToString(), StringComparison.Ordinal);
    }
}
