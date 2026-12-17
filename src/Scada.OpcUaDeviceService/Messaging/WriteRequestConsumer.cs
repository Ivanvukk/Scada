using System.Text.Json;
using System.Threading.Channels;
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
public sealed class WriteRequestConsumer : BackgroundService
{
    // SDS-OPC-335 — Wait between two failed attempts
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(5000);

    private readonly Func<CancellationToken, Task<IConnection>> _connect;
    private readonly IConfiguration _configuration;
    private readonly WriteRequestHandler _handler;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WriteRequestConsumer> _logger;
    // One channel is shared by acknowledgements and replies, which are not thread-safe on it.
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    // SDS-OPC-334 — Restart signal from connection recovery and shutdown
    private readonly Channel<bool> _restart = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true, SingleWriter = false });
    private IConnection? _connection;
    private IChannel? _channel;

    /// <summary>
    /// Creates the consumer, which connects to <see cref="RabbitMqOptions.Uri"/>.
    /// </summary>
    public WriteRequestConsumer(
        IOptions<RabbitMqOptions> options,
        IConfiguration configuration,
        WriteRequestHandler handler,
        TimeProvider timeProvider,
        ILogger<WriteRequestConsumer> logger)
        : this(cancellationToken => CreateConnectionFactory(options.Value.Uri).CreateConnectionAsync(cancellationToken), configuration, handler, timeProvider, logger)
    {
    }

    /// <summary>
    /// Creates the consumer with its own way to open the broker connection. For tests only.
    /// </summary>
    internal WriteRequestConsumer(
        Func<CancellationToken, Task<IConnection>> connect,
        IConfiguration configuration,
        WriteRequestHandler handler,
        TimeProvider timeProvider,
        ILogger<WriteRequestConsumer> logger)
    {
        _connect = connect;
        _configuration = configuration;
        _handler = handler;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // SDS-OPC-336 — Recovering connection with a 10 s heartbeat
    private static ConnectionFactory CreateConnectionFactory(Uri uri)
        => new() { Uri = uri, AutomaticRecoveryEnabled = true, RequestedHeartbeat = RabbitMqOptions.RequestedHeartbeat };

    /// <inheritdoc />
    // SDS-OPC-333, SDS-OPC-334 — Declare and consume again after each restart signal
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Guid.TryParse(_configuration[ManagementMessageConsumer.DeviceIdKey], out var deviceId))
        {
            _logger.LogError("Config key {Key} holds no device id, so no write requests are consumed", ManagementMessageConsumer.DeviceIdKey);
            return;
        }

        var queue = MessageContracts.WriteQueue(deviceId);
        while (await ConsumeUntilSucceededAsync(queue, stoppingToken))
        {
            try
            {
                await _restart.Reader.ReadAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    // SDS-OPC-333, SDS-OPC-335 — Repeat every 5000 ms until declare and consume succeed
    private async Task<bool> ConsumeUntilSucceededAsync(string queue, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // A restart signal raised before this attempt is answered by it.
            while (_restart.Reader.TryRead(out _))
            {
            }

            // A closed connection is recovering: an attempt on it fails for certain, so only the wait runs.
            if (_connection is null || _connection.IsOpen)
            {
                try
                {
                    await ConsumeAsync(queue, stoppingToken);
                    return true;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return false;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Consuming write requests failed, retrying in {Delay} ms", RetryDelay.TotalMilliseconds);
                }
            }

            try
            {
                await Task.Delay(RetryDelay, _timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        return false;
    }

    // SDS-OPC-106, SDS-OPC-121 — Consume the write queue with manual acknowledgement
    private async Task ConsumeAsync(string queue, CancellationToken cancellationToken)
    {
        var connection = _connection ??= await ConnectAsync(cancellationToken);
        await CloseChannelAsync(cancellationToken);
        var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        _channel = channel;
        // SDS-OPC-282 — Declare the write queue non-durable and exclusive
        await channel.QueueDeclareAsync(queue, durable: MessageContracts.WriteQueueDurable, exclusive: MessageContracts.WriteQueueExclusive, autoDelete: false, cancellationToken: cancellationToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += OnReceivedAsync;
        await channel.BasicConsumeAsync(queue, autoAck: false, consumer, cancellationToken);
        _logger.LogInformation("Consuming write requests from {Queue}", queue);
    }

    // SDS-OPC-334 — Restart the loop on recovery and shutdown of the connection
    private async Task<IConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        var connection = await _connect(cancellationToken);
        connection.RecoverySucceededAsync += OnConnectionEventAsync;
        connection.ConnectionShutdownAsync += OnConnectionEventAsync;
        return connection;
    }

    private Task OnConnectionEventAsync(object sender, AsyncEventArgs args)
    {
        _restart.Writer.TryWrite(true);
        return Task.CompletedTask;
    }

    // SDS-OPC-334 — A restarted loop replaces the channel and its consumer
    private async Task CloseChannelAsync(CancellationToken cancellationToken)
    {
        var channel = _channel;
        _channel = null;
        if (channel is null)
        {
            return;
        }

        if (channel.IsOpen)
        {
            await channel.CloseAsync(cancellationToken);
        }

        await channel.DisposeAsync();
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
            _logger.LogError(ex, "Acknowledging write request {DeliveryTag} failed", args.DeliveryTag);
        }

        WriteValueRequest? request;
        // SDS-OPC-141 — An unreadable request is logged
        try
        {
            request = JsonSerializer.Deserialize<WriteValueRequest>(args.Body.Span, MessageSerializer.Options);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Write request {CorrelationId} is not a valid WriteValueRequest", args.BasicProperties.CorrelationId);
            return;
        }

        if (request is null)
        {
            _logger.LogError("Write request {CorrelationId} has no body", args.BasicProperties.CorrelationId);
            return;
        }

        var replyTo = args.BasicProperties.ReplyTo;
        var correlationId = args.BasicProperties.CorrelationId;
        _handler.Handle(request, response => ReplyAsync(channel, replyTo, correlationId, response));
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
            _logger.LogError(ex, "Replying to write request {CorrelationId} failed", correlationId);
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            await CloseChannelAsync(cancellationToken);
            if (_connection is not null)
            {
                await _connection.CloseAsync(cancellationToken);
                await _connection.DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Closing the write request connection failed");
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _channelLock.Dispose();
        base.Dispose();
    }
}
