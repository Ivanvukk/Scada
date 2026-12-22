using System.Text.Json;
using System.Threading.Channels;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.OpcUaDeviceService.Configuration;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Consumes the requests of one device queue from the broker, hands each one to <see cref="Handle"/>,
/// and sends its reply to the request's <c>reply-to</c> with the request's <c>correlation-id</c>.
/// </summary>
/// <typeparam name="TRequest">Body of a request.</typeparam>
/// <typeparam name="TResponse">Body of a reply.</typeparam>
// SDS-OPC-106, SDS-CMP-70 — Request queue consumer with replies (ADR-0002)
public abstract class RequestQueueConsumer<TRequest, TResponse> : BackgroundService
    where TRequest : class
{
    // SDS-OPC-335 — Wait between two failed attempts
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(5000);

    private readonly Func<CancellationToken, Task<IConnection>> _connect;
    private readonly IConfiguration _configuration;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly string _requestKind;
    // One channel is shared by acknowledgements and replies, which are not thread-safe on it.
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    // SDS-OPC-334 — Restart signal from connection recovery and shutdown
    private readonly Channel<bool> _restart = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true, SingleWriter = false });
    private IConnection? _connection;
    private IChannel? _channel;

    /// <summary>
    /// Creates the consumer with its way to open the broker connection.
    /// </summary>
    /// <param name="connect">Opens the broker connection.</param>
    /// <param name="configuration">Configuration holding <c>Device:Id</c>.</param>
    /// <param name="timeProvider">Time provider of the retry wait.</param>
    /// <param name="logger">Logger of the derived consumer.</param>
    /// <param name="requestKind">Kind of request in log entries, such as <c>write</c>.</param>
    private protected RequestQueueConsumer(
        Func<CancellationToken, Task<IConnection>> connect,
        IConfiguration configuration,
        TimeProvider timeProvider,
        ILogger logger,
        string requestKind)
    {
        _connect = connect;
        _configuration = configuration;
        _timeProvider = timeProvider;
        _logger = logger;
        _requestKind = requestKind;
    }

    /// <summary>
    /// Returns the queue of the served device with its declare flags.
    /// </summary>
    /// <param name="deviceId">Id of the served device, from config key <c>Device:Id</c>.</param>
    private protected abstract (string Name, bool Durable, bool Exclusive) Queue(Guid deviceId);

    /// <summary>
    /// Handles one received request. Returns at once: the reply follows through <paramref name="reply"/>.
    /// </summary>
    /// <param name="request">Received request.</param>
    /// <param name="reply">Sends the reply of the request. Never throws.</param>
    private protected abstract void Handle(TRequest request, Func<TResponse, Task> reply);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (TryReadQueue() is { } queue)
        {
            await RunAsync(queue, stoppingToken);
        }
    }

    /// <summary>
    /// Reads the queue of the served device, or logs an Error when <c>Device:Id</c> holds no device id.
    /// </summary>
    /// <returns>The queue, or <c>null</c> without a device id.</returns>
    private protected (string Name, bool Durable, bool Exclusive)? TryReadQueue()
    {
        if (DeviceIdConfiguration.TryRead(_configuration, out var deviceId))
        {
            return Queue(deviceId);
        }

        _logger.LogError("Config key {Key} holds no device id, so no {RequestKind} requests are consumed", DeviceIdConfiguration.Key, _requestKind);
        return null;
    }

    /// <summary>
    /// Declares and consumes the queue, again after each restart signal, until <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    /// <param name="queue">Queue of the served device.</param>
    /// <param name="cancellationToken">Ends the loop. Never thrown.</param>
    // SDS-OPC-333, SDS-OPC-334 — Declare and consume again after each restart signal
    private protected async Task RunAsync((string Name, bool Durable, bool Exclusive) queue, CancellationToken cancellationToken)
    {
        while (await ConsumeUntilSucceededAsync(queue, cancellationToken))
        {
            try
            {
                await _restart.Reader.ReadAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    // SDS-OPC-333, SDS-OPC-335 — Repeat every 5000 ms until declare and consume succeed
    private async Task<bool> ConsumeUntilSucceededAsync((string Name, bool Durable, bool Exclusive) queue, CancellationToken stoppingToken)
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
                    _logger.LogError(ex, "Consuming {RequestKind} requests failed, retrying in {Delay} ms", _requestKind, RetryDelay.TotalMilliseconds);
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

    // SDS-OPC-106, SDS-OPC-121, SDS-CMP-70 — Consume the queue with manual acknowledgement
    private async Task ConsumeAsync((string Name, bool Durable, bool Exclusive) queue, CancellationToken cancellationToken)
    {
        var connection = _connection ??= await ConnectAsync(cancellationToken);
        await CloseChannelAsync(cancellationToken);
        var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        _channel = channel;
        // SDS-OPC-282, SDS-CMP-70 — Declare the queue non-durable and exclusive
        await channel.QueueDeclareAsync(queue.Name, durable: queue.Durable, exclusive: queue.Exclusive, autoDelete: false, cancellationToken: cancellationToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += OnReceivedAsync;
        await channel.BasicConsumeAsync(queue.Name, autoAck: false, consumer, cancellationToken);
        _logger.LogInformation("Consuming {RequestKind} requests from {Queue}", _requestKind, queue.Name);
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
        // SDS-OPC-121, SDS-CMP-71 — Acknowledge on receipt, never requeue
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
            _logger.LogError(ex, "Acknowledging {RequestKind} request {DeliveryTag} failed", _requestKind, args.DeliveryTag);
        }

        TRequest? request;
        // SDS-OPC-141 — An unreadable request is logged
        try
        {
            request = JsonSerializer.Deserialize<TRequest>(args.Body.Span, MessageSerializer.Options);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "{RequestKind} request {CorrelationId} is not a valid {RequestType}", _requestKind, args.BasicProperties.CorrelationId, typeof(TRequest).Name);
            return;
        }

        if (request is null)
        {
            _logger.LogError("{RequestKind} request {CorrelationId} has no body", _requestKind, args.BasicProperties.CorrelationId);
            return;
        }

        var replyTo = args.BasicProperties.ReplyTo;
        var correlationId = args.BasicProperties.CorrelationId;
        Handle(request, response => ReplyAsync(channel, replyTo, correlationId, response));
    }

    // SDS-OPC-106, SDS-OPC-97, SDS-CMP-70 — Reply to ReplyTo with the request's CorrelationId
    private async Task ReplyAsync(IChannel channel, string? replyTo, string? correlationId, TResponse response)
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
            _logger.LogError(ex, "Replying to {RequestKind} request {CorrelationId} failed", _requestKind, correlationId);
        }
    }

    /// <summary>
    /// Closes the channel and the connection, so the next <see cref="RunAsync"/> opens a new connection.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    private protected async Task CloseConnectionAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CloseChannelAsync(cancellationToken);
            if (Interlocked.Exchange(ref _connection, null) is { } connection)
            {
                await connection.CloseAsync(cancellationToken);
                await connection.DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Closing the {RequestKind} request connection failed", _requestKind);
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await CloseConnectionAsync(cancellationToken);
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _channelLock.Dispose();
        base.Dispose();
    }
}
