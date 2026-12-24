using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Scada.JobService.IntegrationTests.Rig;

namespace Scada.JobService.IntegrationTests.SystemTests;

/// <summary>
/// The device list read from the ManagementService, a ManagementService that cannot be reached, and CORS for the Production UI.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "System")]
public sealed class DeviceListTests(PostgresFixture postgres)
{
    // Development value of Cors:AllowedOrigins in appsettings.Development.json; the test host runs in Development.
    private const string AllowedOrigin = "http://localhost:5103";

    [Fact]
    [Trait("Requirement", "FDS-JOB-05.6")]
    [Trait("Requirement", "SDS-JOB-115")]
    [Trait("Requirement", "SDS-JOB-119")]
    [Trait("Requirement", "SDS-JOB-122")]
    [Trait("Requirement", "SDS-JOB-123")]
    public async Task Device_list_returns_id_and_name_of_each_device_of_the_ManagementService()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        var press = service.Management.AddDevice(name: "Press 1");
        var removed = service.Management.AddDevice(name: "Press 2");
        var other = service.Management.AddDevice(name: "Press 3");
        service.Management.RemoveDevice(removed);

        using var response = await client.GetAsync("/api/devices");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var devices = (await response.Content.ReadFromJsonAsync<JsonArray>())!;
        var expected = new Dictionary<Guid, string> { [press] = "Press 1", [other] = "Press 3" };
        Assert.Equal(expected.Count, devices.Count);
        foreach (var device in devices)
        {
            var item = device!.AsObject();
            Assert.Equal(["id", "name"], item.Select(p => p.Key).ToList());
            Assert.Equal(expected[Guid.Parse(item["id"]!.GetValue<string>())], item["name"]!.GetValue<string>());
        }
    }

    [Fact]
    [Trait("Requirement", "SDS-JOB-118")]
    public async Task Unreachable_ManagementService_answers_500()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        service.Management.Unreachable = true;

        using var list = await client.GetAsync("/api/devices");
        using var create = await JobApi.PostAsync(client, JobApi.NewJob(Guid.NewGuid(), JobApi.UniqueDay()));

        Assert.Equal(HttpStatusCode.InternalServerError, list.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, create.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "SDS-JOB-120")]
    [Trait("Requirement", "SDS-JOB-123")]
    public async Task Request_from_the_allowed_origin_gets_the_CORS_header()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{JobApi.Jobs}?day={JobApi.Day(JobApi.UniqueDay())}");
        request.Headers.Add("Origin", AllowedOrigin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    [Fact]
    [Trait("Requirement", "SDS-JOB-120")]
    public async Task Preflight_from_the_allowed_origin_allows_any_method_and_header()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, $"{JobApi.Jobs}/{Guid.NewGuid()}");
        request.Headers.Add("Origin", AllowedOrigin);
        request.Headers.Add("Access-Control-Request-Method", "DELETE");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(AllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains("DELETE", response.Headers.GetValues("Access-Control-Allow-Methods").Single(), StringComparison.Ordinal);
        Assert.Contains("content-type", response.Headers.GetValues("Access-Control-Allow-Headers").Single(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Requirement", "SDS-JOB-120")]
    public async Task Request_from_another_origin_gets_no_CORS_header()
    {
        await using var service = postgres.StartService();
        var client = service.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{JobApi.Jobs}?day={JobApi.Day(JobApi.UniqueDay())}");
        request.Headers.Add("Origin", "http://elsewhere.example");

        using var response = await client.SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
