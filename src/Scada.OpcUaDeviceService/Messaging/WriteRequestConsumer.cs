using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.OpcUaDeviceService.Writing;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Consumes the write requests of the served device from the broker, hands each one to <see cref="WriteRequestHandler"/>,
/// and sends its reply to the request's <c>reply-to</c> with the request's <c>correlation-id</c>.
/// </summary>
// SDS-OPC-106 — Write queue consumer with replies (ADR-0002)
public sealed class WriteRequestConsumer(
    IOptions<RabbitMqOptions> options,
    IConfiguration configuration,
    WriteRequestHandler handler,
    TimeProvider timeProvider,
    ILogger<WriteRequestConsumer> logger) : BackgroundService
{
    private static readonly TimeSpan ConnectRetryDelay = TimeSpan.FromMilliseconds(5000);

    // One channel is shared by acknowledgements and replies, which are not thread-safe on it.
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Guid.TryParse(configuration[ManagementMessageConsumer.DeviceIdKey], out var deviceId))
        {
            logger.LogError("Config key {Key} holds no device id, so no write requests are consumed", ManagementMessageConsumer.DeviceIdKey);
            return;
        }

        var factory = new ConnectionFactory { Uri = options.Value.Uri, AutomaticRecoveryEnabled = true };
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(factory, MessageContracts.WriteQueue(deviceId), stoppingToken);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Consuming write requests failed, retrying in {Delay} ms", ConnectRetryDelay.TotalMilliseconds);
            }

            try
            {
                await Task.Delay(ConnectRetryDelay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    // SDS-OPC-106, SDS-OPC-121 — Consume the write queue with manual acknowledgement
    private async Task ConsumeAsync(ConnectionFactory factory, string queue, CancellationToken cancellationToken)
    {
        var connection = await factory.CreateConnectionAsync(cancellationToken);
        try
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            // SDS-OPC-282 — Declare the write queue non-durable
            await channel.QueueDeclareAsync(queue, durable: MessageContracts.WriteQueueDurable, exclusive: MessageContracts.WriteQueueExclusive, autoDelete: false, cancellationToken: cancellationToken);
            _channel = channel;
            _connection = connection;
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += OnReceivedAsync;
            await channel.BasicConsumeAsync(queue, autoAck: false, consumer, cancellationToken);
            logger.LogInformation("Consuming write requests from {Queue}", queue);
        }
        catch
        {
            _channel = null;
            _connection = null;
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task OnReceivedAsync(object sender, BasicDeliverEventArgs args)
    {
        var channel = ((AsyncEventingBasicConsumer)sender).Channel;
        // SDS-OPC-121 — Acknowledge on receipt, never requeue
        try
        {
            await _channelLock.WaitAsync(args.CancellationToken);
            try
            {
                await channel.BasicAckAsync(args.DeliveryTag, multiple: false, args.CancellationToken);
            }
            finally
            {
                _channelLock.Release();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Acknowledging write request {DeliveryTag} failed", args.DeliveryTag);
        }

        WriteValueRequest? request;
        // SDS-OPC-141 — An unreadable request is logged
        try
        {
            request = JsonSerializer.Deserialize<WriteValueRequest>(args.Body.Span, MessageSerializer.Options);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Write request {CorrelationId} is not a valid WriteValueRequest", args.BasicProperties.CorrelationId);
            return;
        }

        if (request is null)
        {
            logger.LogError("Write request {CorrelationId} has no body", args.BasicProperties.CorrelationId);
            return;
        }

        var replyTo = args.BasicProperties.ReplyTo;
        var correlationId = args.BasicProperties.CorrelationId;
        handler.Handle(request, response => ReplyAsync(channel, replyTo, correlationId, response));
    }

    // SDS-OPC-106, SDS-OPC-97 — Reply to ReplyTo with the request's CorrelationId
    private async Task ReplyAsync(IChannel channel, string? replyTo, string? correlationId, WriteValueResponse response)
    {
        if (string.IsNullOrEmpty(replyTo) || !channel.IsOpen)
        {
            return;
        }

        var properties = new BasicProperties { ContentType = MessageContracts.JsonContentType, CorrelationId = correlationId };
        var body = JsonSerializer.SerializeToUtf8Bytes(response, MessageSerializer.Options);
        // SDS-OPC-141 — A failed reply is logged, never thrown
        try
        {
            await _channelLock.WaitAsync();
            try
            {
                await channel.BasicPublishAsync(string.Empty, replyTo, mandatory: false, properties, body);
            }
            finally
            {
                _channelLock.Release();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Replying to write request {CorrelationId} failed", correlationId);
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            if (_channel is not null)
            {
                await _channel.CloseAsync(cancellationToken);
                await _channel.DisposeAsync();
            }

            if (_connection is not null)
            {
                await _connection.CloseAsync(cancellationToken);
                await _connection.DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Closing the write request connection failed");
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _channelLock.Dispose();
        base.Dispose();
    }
}
