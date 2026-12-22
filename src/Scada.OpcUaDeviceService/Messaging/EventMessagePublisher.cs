using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Messaging;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes <see cref="EventMessage"/> to the RabbitMQ broker for each event received from an Interface.
/// Connects in the background and retries until the broker is reachable. Messages are dropped while it is not.
/// </summary>
// SDS-CMP-126, SDS-CMP-66 — Event message publisher
public sealed class EventMessagePublisher(
    IOptions<RabbitMqOptions> options,
    TimeProvider timeProvider,
    ILogger<EventMessagePublisher> logger) : BackgroundService
{
    // Events of several notifications never publish on the one RabbitMQ channel at the same time.
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    /// <summary>
    /// Publishes one event message, or drops it while the broker connection is not open.
    /// </summary>
    /// <param name="message">The event message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-CMP-126, SDS-CMP-66 — Transient publish to scada.device-events, dropped while down
    internal async ValueTask PublishAsync(EventMessage message, CancellationToken cancellationToken)
    {
        var channel = Volatile.Read(ref _channel);
        // SDS-CMP-66 — Drop the message while the broker connection is not open
        if (Volatile.Read(ref _connection) is not { IsOpen: true } || channel is null)
        {
            return;
        }

        await _channelLock.WaitAsync(cancellationToken);
        try
        {
            await channel.BasicPublishAsync(
                MessageContracts.DeviceEventsExchange,
                MessageContracts.DeviceEventsRoutingKey(message.DeviceId),
                mandatory: false,
                // SDS-CMP-66 — Delivery mode 1
                MessageContracts.TransientJson(timeProvider.GetUtcNow()),
                JsonSerializer.SerializeToUtf8Bytes(message, MessageSerializer.Options).AsMemory(),
                cancellationToken);
        }
        finally
        {
            _channelLock.Release();
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // SDS-OPC-336, SDS-OPC-349 — Recovering connection with a 10 s heartbeat
        var factory = BrokerConnection.CreateFactory(options.Value);
        // SDS-OPC-350 — Retry the connection every 5000 ms
        await BrokerConnection.RetryUntilSucceededAsync(
            ct => ConnectAsync(factory, ct),
            ex => logger.LogError(ex, "Connecting the event message publisher to the message broker failed, retrying in {Delay} ms",
                BrokerConnection.RetryDelay.TotalMilliseconds),
            timeProvider,
            stoppingToken);
    }

    private async Task ConnectAsync(ConnectionFactory factory, CancellationToken cancellationToken)
    {
        var connection = await factory.CreateConnectionAsync(cancellationToken);
        try
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            // SDS-CMP-126 — Declare scada.device-events as a durable topic exchange
            await channel.ExchangeDeclareAsync(
                MessageContracts.DeviceEventsExchange,
                MessageContracts.DeviceEventsExchangeType,
                durable: MessageContracts.DeviceEventsExchangeDurable,
                autoDelete: false,
                cancellationToken: cancellationToken);
            Volatile.Write(ref _channel, channel);
            Volatile.Write(ref _connection, connection);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        var connection = Interlocked.Exchange(ref _connection, null);
        var channel = Interlocked.Exchange(ref _channel, null);
        if (connection is null)
        {
            return;
        }

        try
        {
            if (channel is not null)
            {
                await channel.CloseAsync(cancellationToken);
                await channel.DisposeAsync();
            }

            await connection.CloseAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Closing the event message publisher connection failed");
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _channelLock.Dispose();
        base.Dispose();
    }
}
