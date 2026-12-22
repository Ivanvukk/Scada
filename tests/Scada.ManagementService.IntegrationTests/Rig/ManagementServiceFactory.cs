using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Scada.ManagementService.IntegrationTests.Rig;

/// <summary>
/// The ManagementService in memory, on the database of <see cref="PostgresFixture"/>.
/// When <paramref name="webRoot"/> is set, the service serves its static files from that folder only.
/// When <paramref name="brokerUri"/> is set, the service connects to that message broker.
/// </summary>
public sealed class ManagementServiceFactory(string connectionString, string? webRoot = null, Uri? brokerUri = null)
    : WebApplicationFactory<Program>
{
    /// <summary>Static web assets manifest path that never exists, so the host loads no manifest.</summary>
    private static readonly string NoStaticWebAssetsManifest =
        Path.Combine(AppContext.BaseDirectory, "no-static-web-assets.runtime.json");

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:ManagementDb", connectionString);
        if (brokerUri is not null)
        {
            builder.UseSetting("RabbitMq:Uri", brokerUri.ToString());
        }

        // The test host runs in Development, where the build's static web assets manifest maps the project's wwwroot
        // in front of the web root, and a manifest left over from an earlier build names a wwwroot that may be gone.
        // Without the manifest the web root is the project's physical wwwroot, or the folder given below.
        builder.UseSetting(WebHostDefaults.StaticWebAssetsKey, NoStaticWebAssetsManifest);
        if (webRoot is not null)
        {
            builder.UseSetting(WebHostDefaults.WebRootKey, webRoot);
        }
    }
}
