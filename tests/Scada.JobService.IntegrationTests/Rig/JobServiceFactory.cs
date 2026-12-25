using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Scada.JobService.Devices;

namespace Scada.JobService.IntegrationTests.Rig;

/// <summary>
/// The JobService in memory, on the database of the fixture and the device data of <paramref name="management"/>.
/// When <paramref name="brokerUri"/> is set, the service connects to that message broker.
/// </summary>
public sealed class JobServiceFactory(string connectionString, FakeManagementService management, Uri? brokerUri = null)
    : WebApplicationFactory<Program>
{
    /// <summary>The fake ManagementService the service reads device data from.</summary>
    public FakeManagementService Management => management;

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:JobDb", connectionString);
        builder.UseSetting(ManagementClient.BaseUrlKey, FakeManagementService.BaseUrl.ToString());
        if (brokerUri is not null)
        {
            builder.UseSetting("RabbitMq:Uri", brokerUri.ToString());
        }

        builder.ConfigureTestServices(services =>
            services.AddHttpClient<ManagementClient>().ConfigurePrimaryHttpMessageHandler(management.CreateHandler));
    }
}
