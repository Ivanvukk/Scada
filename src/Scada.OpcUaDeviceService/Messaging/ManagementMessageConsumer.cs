using System.Threading.Channels;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Consumes configuration changes and start and stop commands of the served device from the broker
/// and hands each one to the device worker as a <see cref="DeviceCommand"/>.
/// </summary>
// SDS-OPC-29, SDS-OPC-30, SDS-OPC-279 — Device queue consumer, device id via resource attribute
public sealed class ManagementMessageConsumer(
    IOptions<RabbitMqOptions> options,
    IConfiguration configuration,
    Channel<DeviceCommand> commands,
    TimeProvider timeProvider,
    ILogger<ManagementMessageConsumer> logger) : BackgroundService
{
    /// <summary>
    /// Config key of the served device id.
    /// </summary>
    // SDS-OPC-03 — Device id from Device:Id, set by Device__Id
    internal const string DeviceIdKey = "Device:Id";

    private static readonly TimeSpan ConnectRetryDelay = TimeSpan.FromMilliseconds(5000);

    private IConnection? _connection;
    private IChannel? _channel;

    /// <summary>
    /// Maps the AMQP <c>type</c> property of a message to a command.
    /// </summary>
    /// <param name="messageType">Message type from the AMQP properties.</param>
    /// <param name="command">The mapped command.</param>
    /// <returns><c>true</c> if the type is a known command.</returns>
    // SDS-OPC-29, SDS-OPC-273 — Command from the AMQP type, the body is not read
    internal static bool TryMapCommand(string? messageType, out DeviceCommand command)
    {
        switch (messageType)
        {
            case MessageContracts.DeviceConfigMessageType:
                command = DeviceCommand.DeviceConfig;
                return true;
            case MessageContracts.TagConfigMessageType:
                command = DeviceCommand.TagConfig;
                return true;
            case MessageContracts.StartMessageType:
                command = DeviceCommand.Start;
                return true;
            case MessageContracts.StopMessageType:
                command = DeviceCommand.Stop;
                return true;
            default:
                command = default;
                return false;
        }
    }

    /// <summary>
    /// Writes the command of one received message into the worker's command channel.
    /// </summary>
    /// <param name="messageType">Message type from the AMQP properties.</param>
    /// <returns><c>true</c> if the message was a known command and was handed over.</returns>
    // SDS-OPC-30 — Write each message as a DeviceCommand
    internal bool TryAccept(string? messageType)
    {
        if (!TryMapCommand(messageType, out var command))
        {
            logger.LogWarning("Ignoring management message of unknown type {MessageType}", messageType);
            return false;
        }

        return commands.Writer.TryWrite(command);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Guid.TryParse(configuration[DeviceIdKey], out var deviceId))
        {
            logger.LogError("Config key {Key} holds no device id, so no management messages are consumed", DeviceIdKey);
            return;
        }

        // SDS-OPC-336 — Heartbeat of 10 s
        var factory = new ConnectionFactory { Uri = options.Value.Uri, AutomaticRecoveryEnabled = true, RequestedHeartbeat = RabbitMqOptions.RequestedHeartbeat };
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(factory, MessageContracts.DeviceQueue(deviceId), stoppingToken);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Consuming management messages failed, retrying in {Delay} ms", ConnectRetryDelay.TotalMilliseconds);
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

    // SDS-OPC-29 — Consume the device queue with manual acknowledgement
    private async Task ConsumeAsync(ConnectionFactory factory, string queue, CancellationToken cancellationToken)
    {
        var connection = await factory.CreateConnectionAsync(cancellationToken);
        try
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            // SDS-OPC-274 — Declare the command queue durable
            await channel.QueueDeclareAsync(queue, durable: MessageContracts.DeviceQueueDurable, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += OnReceivedAsync;
            await channel.BasicConsumeAsync(queue, autoAck: false, consumer, cancellationToken);
            _channel = channel;
            _connection = connection;
            logger.LogInformation("Consuming management messages from {Queue}", queue);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task OnReceivedAsync(object sender, BasicDeliverEventArgs args)
    {
        var channel = ((AsyncEventingBasicConsumer)sender).Channel;
        try
        {
            if (TryAccept(args.BasicProperties.Type))
            {
                await channel.BasicAckAsync(args.DeliveryTag, multiple: false, args.CancellationToken);
            }
            else
            {
                await channel.BasicRejectAsync(args.DeliveryTag, requeue: false, args.CancellationToken);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Handling management message {DeliveryTag} failed", args.DeliveryTag);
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
            logger.LogError(ex, "Closing the management message connection failed");
        }
    }
}
