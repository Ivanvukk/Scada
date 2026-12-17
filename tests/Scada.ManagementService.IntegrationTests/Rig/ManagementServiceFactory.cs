using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Scada.ManagementService.IntegrationTests.Rig;

/// <summary>
/// The ManagementService in memory, on the database of <see cref="PostgresFixture"/>.
/// </summary>
public sealed class ManagementServiceFactory(string connectionString) : WebApplicationFactory<Program>
{
    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:ManagementDb", connectionString);
    }
}
