using System.Buffers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes value-changed messages to the RabbitMQ broker with publisher confirmations.
/// Connects in the background and retries until the broker is reachable.
/// </summary>
// SDS-OPC-95 — RabbitMQ.Client 7.3.0 implementation of ITagValuePublisher
public sealed class RabbitMqTagValuePublisher(
    IOptions<RabbitMqOptions> options,
    TimeProvider timeProvider,
    ILogger<RabbitMqTagValuePublisher> logger) : BackgroundService, ITagValuePublisher
{
    // SDS-OPC-195 — Start retry delay of 5000 ms
    internal static readonly TimeSpan ConnectRetryDelay = TimeSpan.FromMilliseconds(5000);

    // Each RabbitMQ channel has its own lock, so value and Bad batches never wait on each other.
    private readonly SemaphoreSlim _valueChannelLock = new(1, 1);
    // SDS-OPC-181 — Second channel lock, never taken by the value reader
    private readonly SemaphoreSlim _priorityChannelLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _valueChannel;
    // SDS-OPC-181 — Second channel for Bad batches
    private IChannel? _priorityChannel;
    private int _outageLogged;
    private volatile string _deviceName = string.Empty;

    /// <inheritdoc />
    public event Action? BrokerAvailable;

    /// <inheritdoc />
    public event Action? BrokerUnavailable;

    /// <inheritdoc />
    // SDS-OPC-141, SDS-OPC-278 — Device name for the Error entries
    public string DeviceName
    {
        get => _deviceName;
        set => _deviceName = value;
    }

    /// <inheritdoc />
    public ValueTask<int> PublishBatchAsync(IReadOnlyList<TagValueChanged> messages, CancellationToken cancellationToken)
        => PublishOnAsync(Volatile.Read(ref _valueChannel), _valueChannelLock, messages, cancellationToken);

    /// <inheritdoc />
    // SDS-OPC-181 — Bad batches on the second channel
    public ValueTask<int> PublishPriorityBatchAsync(IReadOnlyList<TagValueChanged> messages, CancellationToken cancellationToken)
        => PublishOnAsync(Volatile.Read(ref _priorityChannel), _priorityChannelLock, messages, cancellationToken);

    private async ValueTask<int> PublishOnAsync(
        IChannel? channel, SemaphoreSlim channelLock, IReadOnlyList<TagValueChanged> messages, CancellationToken cancellationToken)
    {
        // Nothing is confirmed while the broker connection is closed. The one outage Error is logged on shutdown (SDS-OPC-105).
        if (Volatile.Read(ref _connection) is not { IsOpen: true } || channel is null)
        {
            return 0;
        }

        await channelLock.WaitAsync(cancellationToken);
        try
        {
            return await PublishEachAsync(
                messages,
                // SDS-OPC-272, SDS-OPC-299 — Every tag value transient, with message-id and timestamp
                (message, ct) => channel.BasicPublishAsync(
                    MessageContracts.TagValuesExchange,
                    MessageContracts.TagValueRoutingKey(message.TagId),
                    mandatory: false,
                    MessageContracts.TransientJson(timeProvider.GetUtcNow()),
                    JsonSerializer.SerializeToUtf8Bytes(message, MessageSerializer.Options).AsMemory(),
                    ct),
                logger,
                DeviceName,
                cancellationToken);
        }
        finally
        {
            channelLock.Release();
        }
    }

    /// <summary>
    /// Starts one publish per message, then awaits every confirmation, isolating each message's failure.
    /// </summary>
    /// <param name="messages">Messages to publish.</param>
    /// <param name="publishOne">Publishes one message and completes on its broker confirmation.</param>
    /// <param name="logger">Logger for per-message failures.</param>
    /// <param name="deviceName">Name of the served device, for the Error entries.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of confirmed messages.</returns>
    // SDS-OPC-101, SDS-OPC-156, SDS-OPC-198 — Publish all, then await confirmations, catching per message
    internal static async ValueTask<int> PublishEachAsync(
        IReadOnlyList<TagValueChanged> messages,
        Func<TagValueChanged, CancellationToken, ValueTask> publishOne,
        ILogger logger,
        string deviceName,
        CancellationToken cancellationToken)
    {
        var count = messages.Count;
        var pending = ArrayPool<ValueTask>.Shared.Rent(count);
        try
        {
            for (var i = 0; i < count; i++)
            {
                try
                {
                    pending[i] = publishOne(messages[i], cancellationToken);
                }
                catch (Exception ex)
                {
                    pending[i] = ValueTask.FromException(ex);
                }
            }

            var confirmed = 0;
            for (var i = 0; i < count; i++)
            {
                try
                {
                    await pending[i];
                    confirmed++;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Publishing the value of tag {TagId} of device {DeviceName} failed", messages[i].TagId, deviceName);
                }
            }

            return confirmed;
        }
        finally
        {
            Array.Clear(pending, 0, count);
            ArrayPool<ValueTask>.Shared.Return(pending);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // SDS-OPC-102 — Automatic connection recovery enabled
        var factory = new ConnectionFactory
        {
            // SDS-OPC-247 — Connect to RabbitMq:Uri
            Uri = options.Value.Uri,
            AutomaticRecoveryEnabled = true,
            // SDS-OPC-336 — Heartbeat of 10 s
            RequestedHeartbeat = RabbitMqOptions.RequestedHeartbeat
        };

        // SDS-OPC-195 — Retry the first connection every 5000 ms
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConnectAsync(factory, stoppingToken);
                // SDS-OPC-196 — Broker available after the first connection
                RaiseBrokerAvailable();
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            // SDS-OPC-141 — Error with exception and device name
            catch (Exception ex)
            {
                logger.LogError(ex, "Connecting device {DeviceName} to the message broker failed, retrying in {Delay} ms", DeviceName, ConnectRetryDelay.TotalMilliseconds);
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
            var channelOptions = new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
            var channel = await connection.CreateChannelAsync(channelOptions, cancellationToken);
            // SDS-OPC-181 — Second channel with confirmations for Bad batches
            var priorityChannel = await connection.CreateChannelAsync(channelOptions, cancellationToken);

            // SDS-OPC-249 — Declare scada.tag-values as a durable topic exchange
            await channel.ExchangeDeclareAsync(
                MessageContracts.TagValuesExchange,
                MessageContracts.TagValuesExchangeType,
                durable: MessageContracts.TagValuesExchangeDurable,
                autoDelete: false,
                cancellationToken: cancellationToken);

            // SDS-OPC-196 — Broker available after every recovery
            connection.RecoverySucceededAsync += OnRecoverySucceededAsync;
            // SDS-OPC-236 — Broker unavailable on every connection shutdown
            connection.ConnectionShutdownAsync += OnConnectionShutdownAsync;
            Volatile.Write(ref _valueChannel, channel);
            Volatile.Write(ref _priorityChannel, priorityChannel);
            Volatile.Write(ref _connection, connection);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private Task OnRecoverySucceededAsync(object sender, AsyncEventArgs args)
    {
        RaiseBrokerAvailable();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Handles a shutdown of the broker connection: logs the outage once and raises <see cref="BrokerUnavailable"/>.
    /// </summary>
    /// <param name="sender">Connection that was shut down.</param>
    /// <param name="args">Shutdown details.</param>
    // SDS-OPC-105, SDS-OPC-236 — Outage Error once, then BrokerUnavailable
    internal Task OnConnectionShutdownAsync(object sender, ShutdownEventArgs args)
    {
        LogOutageOnce();
        try
        {
            BrokerUnavailable?.Invoke();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Handling broker unavailability of device {DeviceName} failed", DeviceName);
        }

        return Task.CompletedTask;
    }

    private void RaiseBrokerAvailable()
    {
        Interlocked.Exchange(ref _outageLogged, 0);
        logger.LogInformation("Message broker is available");
        try
        {
            BrokerAvailable?.Invoke();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Handling broker availability of device {DeviceName} failed", DeviceName);
        }
    }

    // SDS-OPC-105 — One Error entry per broker outage
    private void LogOutageOnce()
    {
        if (Interlocked.Exchange(ref _outageLogged, 1) == 0)
        {
            logger.LogError("Message broker connection of device {DeviceName} is closed, value-changed messages are dropped until it is available", DeviceName);
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        var connection = Interlocked.Exchange(ref _connection, null);
        var channel = Interlocked.Exchange(ref _valueChannel, null);
        var priorityChannel = Interlocked.Exchange(ref _priorityChannel, null);
        if (connection is null)
        {
            return;
        }

        connection.RecoverySucceededAsync -= OnRecoverySucceededAsync;
        connection.ConnectionShutdownAsync -= OnConnectionShutdownAsync;
        try
        {
            foreach (var open in new[] { channel, priorityChannel })
            {
                if (open is not null)
                {
                    await open.CloseAsync(cancellationToken);
                    await open.DisposeAsync();
                }
            }

            await connection.CloseAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Closing the message broker connection of device {DeviceName} failed", DeviceName);
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _valueChannelLock.Dispose();
        _priorityChannelLock.Dispose();
        base.Dispose();
    }
}
