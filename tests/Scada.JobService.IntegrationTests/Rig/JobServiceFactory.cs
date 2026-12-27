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

    /// <summary>The fake EventService the service reads job list requests from.</summary>
    public FakeEventService Events { get; } = new();

    /// <summary>The fake TagService the service reads the active job of a machine from.</summary>
    public FakeTagService Tags { get; } = new();

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:JobDb", connectionString);
        builder.UseSetting(ManagementClient.BaseUrlKey, FakeManagementService.BaseUrl.ToString());
        builder.UseSetting(EventClient.BaseUrlKey, FakeEventService.BaseUrl.ToString());
        builder.UseSetting(TagClient.BaseUrlKey, FakeTagService.BaseUrl.ToString());
        if (brokerUri is not null)
        {
            builder.UseSetting("RabbitMq:Uri", brokerUri.ToString());
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient<ManagementClient>().ConfigurePrimaryHttpMessageHandler(management.CreateHandler);
            services.AddHttpClient<EventClient>().ConfigurePrimaryHttpMessageHandler(Events.CreateHandler);
            services.AddHttpClient<TagClient>().ConfigurePrimaryHttpMessageHandler(Tags.CreateHandler);
        });
    }
}
