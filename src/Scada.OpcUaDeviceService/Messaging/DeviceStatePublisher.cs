using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Domain.Devices;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes <see cref="DeviceStateMessage"/> to the RabbitMQ broker on every state change and on each heartbeat tick.
/// Connects in the background and retries until the broker is reachable. Messages are dropped while it is not.
/// </summary>
// SDS-OPC-131, SDS-OPC-132, SDS-OPC-279 — State publisher, device id via resource attribute
public sealed class DeviceStatePublisher(
    IOptions<RabbitMqOptions> options,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<DeviceStatePublisher> logger) : BackgroundService, IDeviceStatePublisher
{
    // SDS-OPC-132 — Heartbeat every 500 ms
    internal static readonly TimeSpan HeartbeatPeriod = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan ConnectRetryDelay = TimeSpan.FromMilliseconds(5000);

    // SDS-OPC-300 — Capacity of the change queue
    internal const int ChangeQueueCapacity = 100;

    private readonly Guid _deviceId = Guid.TryParse(configuration[ManagementMessageConsumer.DeviceIdKey], out var id) ? id : Guid.Empty;
    // SDS-OPC-300 — Bounded change queue dropping the oldest change
    private readonly Channel<DeviceStateMessage> _changes = Channel.CreateBounded<DeviceStateMessage>(
        new BoundedChannelOptions(ChangeQueueCapacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = false });
    // One RabbitMQ channel is shared by the change and heartbeat loops, which never publish on it at the same time.
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private int _state = (int)DeviceState.Stopped;
    private volatile bool _configurationOutdated;
    private IConnection? _connection;
    private IChannel? _channel;

    /// <summary>
    /// The last reported device state, republished on each heartbeat tick.
    /// </summary>
    internal DeviceState CurrentState => (DeviceState)Volatile.Read(ref _state);

    /// <inheritdoc />
    // SDS-OPC-131, SDS-OPC-244 — Queue one message per state change
    public void Report(DeviceState state)
    {
        Volatile.Write(ref _state, (int)state);
        _changes.Writer.TryWrite(new DeviceStateMessage(_deviceId, state, _configurationOutdated, timeProvider.GetUtcNow().UtcDateTime));
    }

    /// <inheritdoc />
    // SDS-OPC-244, SDS-OPC-298 — Flag carried by later changes and heartbeats
    public void ReportConfigurationOutdated(bool outdated) => _configurationOutdated = outdated;

    /// <summary>
    /// Publishes every reported change and the current state on each heartbeat tick until cancelled.
    /// </summary>
    /// <param name="publish">Publishes one message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    internal Task RunAsync(Func<DeviceStateMessage, CancellationToken, ValueTask> publish, CancellationToken cancellationToken)
        => Task.WhenAll(PublishChangesAsync(publish, cancellationToken), PublishHeartbeatsAsync(publish, cancellationToken));

    // SDS-OPC-131 — Publish each change in order
    private async Task PublishChangesAsync(Func<DeviceStateMessage, CancellationToken, ValueTask> publish, CancellationToken cancellationToken)
    {
        await foreach (var message in _changes.Reader.ReadAllAsync(cancellationToken))
        {
            await PublishOneAsync(publish, message, cancellationToken);
        }
    }

    // SDS-OPC-132 — Republish the current state on each 500 ms tick
    private async Task PublishHeartbeatsAsync(Func<DeviceStateMessage, CancellationToken, ValueTask> publish, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(HeartbeatPeriod, timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            // SDS-OPC-244 — Heartbeat carries the configuration outdated flag
            var message = new DeviceStateMessage(_deviceId, CurrentState, _configurationOutdated, timeProvider.GetUtcNow().UtcDateTime);
            await PublishOneAsync(publish, message, cancellationToken);
        }
    }

    private async Task PublishOneAsync(
        Func<DeviceStateMessage, CancellationToken, ValueTask> publish, DeviceStateMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await publish(message, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Publishing device state {State} failed", message.State);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_deviceId == Guid.Empty)
        {
            logger.LogError("Config key {Key} holds no device id, so no device state is published", ManagementMessageConsumer.DeviceIdKey);
            return;
        }

        var connecting = ConnectWithRetryAsync(stoppingToken);
        try
        {
            await RunAsync(PublishToBrokerAsync, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown.
        }

        await connecting;
    }

    private async Task ConnectWithRetryAsync(CancellationToken stoppingToken)
    {
        // SDS-OPC-336 — Heartbeat of 10 s
        var factory = new ConnectionFactory { Uri = options.Value.Uri, AutomaticRecoveryEnabled = true, RequestedHeartbeat = RabbitMqOptions.RequestedHeartbeat };
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConnectAsync(factory, stoppingToken);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Connecting the device state publisher to the message broker failed, retrying in {Delay} ms",
                    ConnectRetryDelay.TotalMilliseconds);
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

    private async Task ConnectAsync(ConnectionFactory factory, CancellationToken cancellationToken)
    {
        var connection = await factory.CreateConnectionAsync(cancellationToken);
        try
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            // SDS-OPC-271 — Declare scada.device-state as a durable topic exchange
            await channel.ExchangeDeclareAsync(
                MessageContracts.DeviceStateExchange,
                MessageContracts.DeviceStateExchangeType,
                durable: MessageContracts.DeviceStateExchangeDurable,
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

    // SDS-OPC-131, SDS-OPC-244, SDS-OPC-272, SDS-OPC-299 — JSON body, routing key, transient, message-id
    internal async ValueTask PublishToBrokerAsync(DeviceStateMessage message, CancellationToken cancellationToken)
    {
        // Nothing is published while the broker connection is closed. The next heartbeat carries the current state.
        var channel = Volatile.Read(ref _channel);
        // SDS-OPC-308 — Drop the change while the broker connection is not open
        if (Volatile.Read(ref _connection) is not { IsOpen: true } || channel is null)
        {
            return;
        }

        await _channelLock.WaitAsync(cancellationToken);
        try
        {
            await channel.BasicPublishAsync(
                MessageContracts.DeviceStateExchange,
                MessageContracts.DeviceStateRoutingKey(message.DeviceId),
                mandatory: false,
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
            logger.LogError(ex, "Closing the device state publisher connection failed");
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
