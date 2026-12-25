using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Scada.TagService.Tags;

namespace Scada.TagService.IntegrationTests.Rig;

/// <summary>
/// The TagService in memory, on the broker at <paramref name="brokerUri"/> and the tags of <paramref name="management"/>.
/// </summary>
public sealed class TagServiceFactory(Uri brokerUri, FakeManagementService management) : WebApplicationFactory<Program>
{
    /// <summary>The fake ManagementService the service reads tags from.</summary>
    public FakeManagementService Management => management;

    /// <summary>Every log entry of the service.</summary>
    public LogCapture Logs { get; } = new();

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("RabbitMq:Uri", brokerUri.ToString());
        builder.UseSetting(ManagementClient.BaseUrlKey, FakeManagementService.BaseUrl.ToString());
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(services =>
            services.AddHttpClient<ManagementClient>().ConfigurePrimaryHttpMessageHandler(management.CreateHandler));
    }
}
