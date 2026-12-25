using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.Messaging;

namespace Scada.TagService.Values;

/// <summary>
/// Consumes every tag value message from the broker and keeps it as the current value of its tag.
/// </summary>
// SDS-TWT-05 — Hosted consumer of tag value messages
internal sealed class TagValueConsumer(
    IOptions<RabbitMqOptions> options,
    CurrentValueStore store,
    ILogger<TagValueConsumer> logger) : BackgroundService
{
    // SDS-TWT-06 — Exchange scada.tag-values, durable topic
    private const string TagValuesExchange = "scada.tag-values";
    private const string TagValuesExchangeType = "topic";
    private const bool TagValuesExchangeDurable = true;

    // SDS-TWT-07 — Binding key of every tag value message
    private const string TagValuesBindingKey = "tag.#";

    // SDS-TWT-07 — Classic queue type argument
    private static readonly Dictionary<string, object?> ClassicQueue = new() { ["x-queue-type"] = "classic" };

    private IConnection? _connection;
    private IChannel? _channel;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // SDS-TWT-05 — Connection factory of Scada.Messaging
        var factory = BrokerConnection.CreateFactory(options.Value);
        // SDS-TWT-48 — Log an Error and retry every 5000 ms
        await BrokerConnection.RetryUntilSucceededAsync(
            ct => ConsumeAsync(factory, ct),
            ex => TagValueLog.ConsumeFailed(logger, BrokerConnection.RetryDelay.TotalMilliseconds, ex),
            TimeProvider.System,
            stoppingToken);
    }

    // SDS-TWT-06, SDS-TWT-07, SDS-TWT-08 — Declare, bind, and consume with automatic acknowledgement
    private async Task ConsumeAsync(ConnectionFactory factory, CancellationToken cancellationToken)
    {
        var connection = await factory.CreateConnectionAsync(cancellationToken);
        try
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            await channel.ExchangeDeclareAsync(
                TagValuesExchange,
                TagValuesExchangeType,
                durable: TagValuesExchangeDurable,
                autoDelete: false,
                cancellationToken: cancellationToken);
            // SDS-TWT-07 — Own server-named, exclusive, auto-delete, non-durable queue
            var queue = await channel.QueueDeclareAsync(
                string.Empty, durable: false, exclusive: true, autoDelete: true, arguments: ClassicQueue, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(queue.QueueName, TagValuesExchange, TagValuesBindingKey, cancellationToken: cancellationToken);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += OnReceivedAsync;
            await channel.BasicConsumeAsync(queue.QueueName, autoAck: true, consumer, cancellationToken);
            _channel = channel;
            _connection = connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private Task OnReceivedAsync(object sender, BasicDeliverEventArgs args)
    {
        TagValueMessage? message;
        try
        {
            // SDS-TWT-08 — Deserialize with JsonSerializerOptions.Web
            message = JsonSerializer.Deserialize<TagValueMessage>(args.Body.Span, JsonSerializerOptions.Web);
        }
        // SDS-TWT-09 — Unreadable body: log a Warning and drop it
        catch (JsonException ex)
        {
            TagValueLog.Unreadable(logger, args.DeliveryTag, ex);
            return Task.CompletedTask;
        }

        // SDS-TWT-09 — A JSON null body is dropped as unreadable
        if (message is null)
        {
            TagValueLog.Unreadable(logger, args.DeliveryTag, null);
            return Task.CompletedTask;
        }

        // SDS-TWT-11 — Keep as the tag's current value
        store.Set(message);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
    }
}
