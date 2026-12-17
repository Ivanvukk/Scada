using System.Net;
using Scada.ManagementService.IntegrationTests.Rig;

namespace Scada.ManagementService.IntegrationTests.SystemTests;

/// <summary>
/// The ManagementService serves the configuration UI files at its own address, with a fallback to index.html for client routes.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "System")]
public sealed class UiHostingTests(PostgresFixture postgres) : IDisposable
{
    private const string IndexHtml = "<!doctype html><title>ui-hosting-test</title>";
    private const string ScriptJs = "console.log('ui-hosting-test');";

    private readonly string _webRoot = CreateWebRoot();

    [Fact]
    [Trait("Requirement", "FDS-UI-01.1")]
    [Trait("Requirement", "FDS-UI-01.2")]
    [Trait("Requirement", "SDS-UI-01")]
    public async Task Root_path_returns_index_html_without_a_login()
    {
        await using var service = postgres.StartService(_webRoot);
        var client = service.CreateClient();

        using var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    [Trait("Requirement", "FDS-UI-01.1")]
    [Trait("Requirement", "SDS-UI-01")]
    public async Task Built_file_is_served_from_the_web_root()
    {
        await using var service = postgres.StartService(_webRoot);
        var client = service.CreateClient();

        using var response = await client.GetAsync("/assets/app.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ScriptJs, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/devices")]
    [InlineData("/devices/0193a2b4-0000-7000-8000-000000000001/edit")]
    [InlineData("/tags/new")]
    [Trait("Requirement", "FDS-UI-01.1")]
    [Trait("Requirement", "SDS-UI-02")]
    public async Task Reload_of_a_client_route_returns_index_html(string path)
    {
        await using var service = postgres.StartService(_webRoot);
        var client = service.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api/unknown")]
    [InlineData("/api/devices/not-a-guid")]
    [Trait("Requirement", "SDS-UI-02")]
    public async Task Unknown_api_path_returns_404_and_not_index_html(string path)
    {
        await using var service = postgres.StartService(_webRoot);
        var client = service.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual(IndexHtml, await response.Content.ReadAsStringAsync());
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    private static string CreateWebRoot()
    {
        var root = Directory.CreateTempSubdirectory("scada-ui-hosting-").FullName;
        File.WriteAllText(Path.Combine(root, "index.html"), IndexHtml);
        Directory.CreateDirectory(Path.Combine(root, "assets"));
        File.WriteAllText(Path.Combine(root, "assets", "app.js"), ScriptJs);
        return root;
    }
}
