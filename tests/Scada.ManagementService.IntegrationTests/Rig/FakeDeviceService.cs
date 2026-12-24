using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.ManagementService.Messaging;

namespace Scada.ManagementService.IntegrationTests.Rig;

/// <summary>
/// Stands in for the device service of one device on its call queue: records each method call request and replies as the test sets.
/// </summary>
internal sealed class FakeDeviceService : IAsyncDisposable
{
    private readonly IChannel _channel;

    private FakeDeviceService(IChannel channel) => _channel = channel;

    /// <summary>One received request: its body and the AMQP properties the client set.</summary>
    public sealed record Request(JsonObject Body, string? ReplyTo, string? CorrelationId, string? ContentType);

    /// <summary>Every request received, in order.</summary>
    public ConcurrentQueue<Request> Requests { get; } = new();

    /// <summary>The reply body sent to each request, or null to send no reply.</summary>
    public string? Reply { get; set; }

    /// <summary>A reply body sent before each reply with a CorrelationId of no request, or null to send none.</summary>
    public string? StrayReply { get; set; }

    /// <summary>Declares the call queue of <paramref name="deviceId"/> non-durable and exclusive and starts consuming it.</summary>
    public static async Task<FakeDeviceService> StartAsync(IConnection connection, Guid deviceId)
    {
        var channel = await connection.CreateChannelAsync();
        var fake = new FakeDeviceService(channel);
        var queue = MethodCallContract.CallQueue(deviceId);
        await channel.QueueDeclareAsync(queue, durable: false, exclusive: true, autoDelete: true);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += fake.OnReceivedAsync;
        await channel.BasicConsumeAsync(queue, autoAck: true, consumer);
        return fake;
    }

    private async Task OnReceivedAsync(object sender, BasicDeliverEventArgs args)
    {
        var properties = args.BasicProperties;
        var body = JsonNode.Parse(Encoding.UTF8.GetString(args.Body.Span))!.AsObject();
        Requests.Enqueue(new Request(body, properties.ReplyTo, properties.CorrelationId, properties.ContentType));
        if (StrayReply is { } stray && properties.ReplyTo is { } strayTo)
        {
            var strayProperties = new BasicProperties { CorrelationId = Guid.NewGuid().ToString(), ContentType = "application/json" };
            await _channel.BasicPublishAsync(string.Empty, strayTo, mandatory: false, strayProperties, Encoding.UTF8.GetBytes(stray));
        }

        if (Reply is { } reply && properties.ReplyTo is { } replyTo)
        {
            var replyProperties = new BasicProperties { CorrelationId = properties.CorrelationId, ContentType = "application/json" };
            await _channel.BasicPublishAsync(string.Empty, replyTo, mandatory: false, replyProperties, Encoding.UTF8.GetBytes(reply));
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _channel.DisposeAsync();
}
