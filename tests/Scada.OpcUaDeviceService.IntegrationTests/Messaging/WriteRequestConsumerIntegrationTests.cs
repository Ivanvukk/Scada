using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.IntegrationTests.Fakes;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Writing;

namespace Scada.OpcUaDeviceService.IntegrationTests.Messaging;

/// <summary>
/// Runs against a RabbitMQ container started by <see cref="BrokerFixture"/>.
/// </summary>
[Collection(BrokerCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WriteRequestConsumerIntegrationTests(BrokerFixture broker, Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "FDS-OPC-16.6")]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "SDS-OPC-106")]
    [Trait("Requirement", "SDS-OPC-282")]
    public async Task Request_on_the_write_queue_is_answered_to_reply_to_with_its_correlation_id()
    {
        var uri = broker.BrokerUri;
        var deviceId = Guid.NewGuid();
        var queue = $"scada.device.{deviceId:D}.write";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Device:Id"] = deviceId.ToString() })
            .Build();
        // A worker that never started has no loaded configuration, so every request is for an unknown tag.
        var worker = new OpcUaDeviceWorker(null!, null!, null!, null!, null!, null!, TimeProvider.System, new ListLogger<OpcUaDeviceWorker>());
        using var handler = new WriteRequestHandler(worker, TimeProvider.System, new ListLogger<WriteRequestHandler>());
        var log = new ListLogger<WriteRequestConsumer>();
        using var consumer = new WriteRequestConsumer(Options.Create(new RabbitMqOptions { Uri = uri }), configuration, handler, TimeProvider.System, log);

        await using var connection = await new ConnectionFactory { Uri = uri }.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        var replyQueue = (await channel.QueueDeclareAsync()).QueueName;
        await consumer.StartAsync(CancellationToken.None);
        try
        {
            // The queue exists once the service consumes it. Until then a request is dropped, so it is sent again.
            BasicGetResult? reply = null;
            await Eventually.HoldsAsync(async ct =>
            {
                var properties = new BasicProperties { Type = "WriteValueRequest", CorrelationId = "corr-1", ReplyTo = replyQueue, ContentType = "application/json" };
                var body = JsonSerializer.SerializeToUtf8Bytes(new { tagId = Guid.NewGuid(), value = 42, requestTimestamp = DateTime.UtcNow });
                await channel.BasicPublishAsync(string.Empty, queue, mandatory: false, properties, body, ct);
                await Task.Delay(200, ct);
                return (reply = await channel.BasicGetAsync(replyQueue, autoAck: true, ct)) is not null;
            }, TimeSpan.FromSeconds(10), "a reply arrives on reply-to");

            Assert.NotNull(reply);
            Assert.Equal("corr-1", reply.BasicProperties.CorrelationId);
            using var json = JsonDocument.Parse(reply.Body);
            Assert.Equal((int)WriteResult.Rejected, json.RootElement.GetProperty("result").GetInt32());
            Assert.Equal((int)WriteRejectReason.UnknownTag, json.RootElement.GetProperty("reason").GetInt32());
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("statusCode").ValueKind);

            // The queue is exclusive to the service's connection: another connection cannot even declare it passively.
            Assert.Equal(ResourceLocked, await PassiveDeclareReplyCodeAsync(connection, queue));
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
            foreach (var (level, exception, message) in log.Entries)
            {
                output.WriteLine($"{level}: {message} {exception}");
            }
        }

        Assert.Equal(0, log.Count(Microsoft.Extensions.Logging.LogLevel.Error));
        // An exclusive queue is deleted with the connection that declared it.
        Assert.Equal(NotFound, await PassiveDeclareReplyCodeAsync(connection, queue));
    }

    /// <summary>AMQP reply code RESOURCE_LOCKED.</summary>
    private const ushort ResourceLocked = 405;

    /// <summary>AMQP reply code NOT_FOUND.</summary>
    private const ushort NotFound = 404;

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
