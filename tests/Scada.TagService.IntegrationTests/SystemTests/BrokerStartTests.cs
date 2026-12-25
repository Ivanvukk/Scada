using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using Scada.TagService.IntegrationTests.Rig;
using Testcontainers.RabbitMq;

namespace Scada.TagService.IntegrationTests.SystemTests;

/// <summary>
/// A TagService that starts before its broker is reachable, on a broker of its own.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BrokerStartTests
{
    private const string User = "scada-it";

    [Fact]
    [Trait("Requirement", "FDS-TWT-07.1")]
    [Trait("Requirement", "SDS-TWT-06")]
    [Trait("Requirement", "SDS-TWT-48")]
    [Trait("Requirement", "SDS-TWT-50")]
    public async Task Value_published_after_the_broker_becomes_reachable_is_served()
    {
        var port = FreePort();
        var password = MessagingFixture.NewPassword();
        await using var container = new RabbitMqBuilder(TestImages.RabbitMq)
            .WithUsername(User)
            .WithPassword(password)
            .WithPortBinding(port, RabbitMqBuilder.RabbitMqPort)
            .Build();
        var brokerUri = new Uri($"amqp://{User}:{password}@localhost:{port}/");
        await using var service = new TagServiceFactory(brokerUri, new FakeManagementService());
        var client = service.CreateClient();
        await Eventually.HoldsAsync(
            () => service.Logs.Entries.Any(e => e.Level == LogLevel.Error && e.Category.EndsWith("TagValueConsumer", StringComparison.Ordinal)),
            TimeSpan.FromSeconds(5),
            "the first connect attempt fails while the broker is down");

        await container.StartAsync();
        await using var connection = await new ConnectionFactory { Uri = brokerUri }.CreateConnectionAsync();
        var tagId = Guid.NewGuid();

        // The service, not the test, declares the exchange: wait until it exists, then publish until the queue is bound.
        await Eventually.HoldsAsync(
            async _ =>
            {
                await using var channel = await connection.CreateChannelAsync();
                try
                {
                    await channel.ExchangeDeclarePassiveAsync(TagValueBus.Exchange);
                    return true;
                }
                catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
                {
                    return false;
                }
            },
            TimeSpan.FromSeconds(15),
            "the TagService declares scada.tag-values after its retry");
        await CurrentValueTests.PublishUntilServedAsync(client, connection, tagId, TagValueBus.Body(tagId, "42", 0, "2026-12-25T10:00:00Z"));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(TagApi.ValuesUrl(tagId))).StatusCode);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
