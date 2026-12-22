using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Calling;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.IntegrationTests.Fakes;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.IntegrationTests.Messaging;

/// <summary>
/// Runs against a RabbitMQ container started by <see cref="BrokerFixture"/>.
/// </summary>
[Collection(BrokerCollection.Name)]
[Trait("Category", "Integration")]
public sealed class MethodCallConsumerIntegrationTests(BrokerFixture broker)
{
    /// <summary>AMQP reply code RESOURCE_LOCKED.</summary>
    private const ushort ResourceLocked = 405;

    /// <summary>AMQP reply code NOT_FOUND.</summary>
    private const ushort NotFound = 404;

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.9")]
    [Trait("Requirement", "FDS-CMP-11.6")]
    [Trait("Requirement", "SDS-CMP-07")]
    [Trait("Requirement", "SDS-CMP-70")]
    public async Task Call_queue_exists_exclusive_to_the_service_only_while_active()
    {
        var uri = broker.BrokerUri;
        var deviceId = Guid.NewGuid();
        var queue = $"scada.device.{deviceId:D}.call";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Device:Id"] = deviceId.ToString() })
            .Build();
        var worker = new OpcUaDeviceWorker(null!, null!, null!, null!, null!, null!, TimeProvider.System, new ListLogger<OpcUaDeviceWorker>());
        using var handler = new MethodCallHandler(worker, TimeProvider.System, new ListLogger<MethodCallHandler>());
        var log = new ListLogger<MethodCallConsumer>();
        using var consumer = new MethodCallConsumer(Options.Create(new RabbitMqOptions { Uri = uri }), configuration, handler, TimeProvider.System, log);
        await using var connection = await new ConnectionFactory { Uri = uri }.CreateConnectionAsync();

        await consumer.StartAsync(CancellationToken.None);
        try
        {
            Assert.Equal(NotFound, await PassiveDeclareReplyCodeAsync(connection, queue));

            consumer.SetActive(true);
            // The exclusive queue of the service's connection refuses even a passive declare from another connection.
            await Eventually.HoldsAsync(async _ => await PassiveDeclareReplyCodeAsync(connection, queue) == ResourceLocked,
                TimeSpan.FromSeconds(10), "the call queue is declared exclusive");

            consumer.SetActive(false);
            await Eventually.HoldsAsync(async _ => await PassiveDeclareReplyCodeAsync(connection, queue) == NotFound,
                TimeSpan.FromSeconds(10), "the call queue is deleted with the service's connection");
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
        }

        Assert.Equal(0, log.Count(Microsoft.Extensions.Logging.LogLevel.Error));
    }

    /// <summary>Declares the queue passively on a new channel and returns the broker's reply code, 0 when the queue is usable.</summary>
    private static async Task<ushort> PassiveDeclareReplyCodeAsync(IConnection connection, string queue)
    {
        await using var channel = await connection.CreateChannelAsync();
        try
        {
            await channel.QueueDeclarePassiveAsync(queue);
            return 0;
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException e)
        {
            return e.ShutdownReason?.ReplyCode ?? ushort.MaxValue;
        }
    }
}
