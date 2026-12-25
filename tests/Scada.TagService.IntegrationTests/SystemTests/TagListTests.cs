using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Scada.TagService.IntegrationTests.Rig;

namespace Scada.TagService.IntegrationTests.SystemTests;

/// <summary>
/// The configured tags read from the ManagementService, its failures, and CORS for the Production UI.
/// </summary>
[Collection(MessagingCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TagListTests(MessagingFixture broker)
{
    // Development value of Cors:AllowedOrigins in appsettings.Development.json; the test host runs in Development.
    private const string AllowedOrigin = "http://localhost:5174";

    [Fact]
    [Trait("Requirement", "FDS-TWT-02.1")]
    [Trait("Requirement", "SDS-TWT-12")]
    [Trait("Requirement", "SDS-TWT-13")]
    [Trait("Requirement", "SDS-TWT-15")]
    [Trait("Requirement", "SDS-TWT-41")]
    [Trait("Requirement", "SDS-TWT-42")]
    [Trait("Requirement", "SDS-MLD-08")]
    public async Task Tag_list_returns_id_and_name_of_each_tag_ordered_by_name()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        var lower = service.Management.AddTag("b_temp");
        var upper = service.Management.AddTag("B_temp");
        var first = service.Management.AddTag("a_temp");

        using var response = await client.GetAsync(TagApi.Tags);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tags = (await response.Content.ReadFromJsonAsync<JsonArray>())!;
        Assert.All(tags, t => Assert.Equal(["id", "name", "deviceId", "address"], t!.AsObject().Select(p => p.Key).ToList()));
        Assert.Equal(["B_temp", "a_temp", "b_temp"], tags.Select(t => t!["name"]!.GetValue<string>()).ToList());
        Assert.Equal([upper, first, lower], tags.Select(t => Guid.Parse(t!["id"]!.GetValue<string>())).ToList());
    }

    [Fact]
    [Trait("Requirement", "FDS-TWT-02.1")]
    [Trait("Requirement", "SDS-TWT-14")]
    [Trait("Requirement", "SDS-TWT-18")]
    [Trait("Requirement", "SDS-TWT-42")]
    public async Task Unreachable_ManagementService_answers_500_problem_details_with_the_CORS_header()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        service.Management.Unreachable = true;
        using var request = new HttpRequestMessage(HttpMethod.Get, TagApi.Tags);
        request.Headers.Add("Origin", AllowedOrigin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(AllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [Trait("Requirement", "FDS-TWT-02.1")]
    [Trait("Requirement", "SDS-TWT-14")]
    public async Task ManagementService_answer_other_than_200_answers_500(HttpStatusCode status)
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        service.Management.FailWith = status;

        using var response = await client.GetAsync(TagApi.Tags);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FDS-TWT-02.2")]
    [Trait("Requirement", "SDS-TWT-03")]
    [Trait("Requirement", "SDS-TWT-42")]
    public async Task Request_from_the_allowed_origin_gets_the_CORS_header()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, TagApi.ValuesUrl(Guid.NewGuid()));
        request.Headers.Add("Origin", AllowedOrigin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    [Fact]
    [Trait("Requirement", "SDS-TWT-03")]
    public async Task Preflight_from_the_allowed_origin_allows_any_method_and_header()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, TagApi.Tags);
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
    [Trait("Requirement", "SDS-TWT-03")]
    public async Task Request_from_another_origin_gets_no_CORS_header()
    {
        await using var service = broker.StartService();
        var client = service.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, TagApi.ValuesUrl(Guid.NewGuid()));
        request.Headers.Add("Origin", "http://elsewhere.example");

        using var response = await client.SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
