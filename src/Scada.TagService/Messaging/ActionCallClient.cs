using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.Messaging;

namespace Scada.TagService.Messaging;

/// <summary>
/// Sends action method call and write requests to the queues of a device and waits for the reply on its own reply queue.
/// </summary>
// SDS-MLD-11 — Method call client on one kept broker connection
internal sealed class ActionCallClient(IOptions<RabbitMqOptions> options, TimeProvider timeProvider) : IAsyncDisposable
{
    /// <summary>Time the client waits for a reply.</summary>
    // SDS-MLD-12 — Reply wait of 10 s
    public static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<byte[]>> _pending = new(StringComparer.Ordinal);
    private IConnection? _connection;
    private IChannel? _channel;
    private string? _replyQueue;

    /// <summary>
    /// Publishes <paramref name="request"/> to the call queue of <paramref name="deviceId"/> and waits for the reply.
    /// Broker failures are not caught.
    /// </summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reply, or <c>null</c> when no reply came within <see cref="ReplyTimeout"/>.</returns>
    // SDS-MLD-11 — Method call on the call queue
    public Task<MethodCallResponse?> CallAsync(Guid deviceId, MethodCallRequest request, CancellationToken cancellationToken) =>
        RequestAsync<MethodCallRequest, MethodCallResponse>(MethodCallContract.CallQueue(deviceId), request, cancellationToken);

    /// <summary>
    /// Publishes <paramref name="request"/> to the write queue of <paramref name="deviceId"/> and waits for the reply.
    /// Broker failures are not caught.
    /// </summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reply, or <c>null</c> when no reply came within <see cref="ReplyTimeout"/>.</returns>
    // SDS-MLD-74 — Write on the write queue, as a method call
    public Task<WriteValueResponse?> WriteAsync(Guid deviceId, WriteValueRequest request, CancellationToken cancellationToken) =>
        RequestAsync<WriteValueRequest, WriteValueResponse>(WriteValueContract.WriteQueue(deviceId), request, cancellationToken);

    // SDS-MLD-11, SDS-MLD-12, SDS-MLD-13 — Publish, wait 10 s, remove the pending call
    private async Task<TResponse?> RequestAsync<TRequest, TResponse>(string queue, TRequest request, CancellationToken cancellationToken)
        where TResponse : class
    {
        var correlationId = Guid.NewGuid().ToString("D");
        var reply = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[correlationId] = reply;
        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(request, MethodCallContract.SerializerOptions);
            await PublishAsync(queue, correlationId, body, cancellationToken);

            byte[] replyBody;
            try
            {
                replyBody = await reply.Task.WaitAsync(ReplyTimeout, timeProvider, cancellationToken);
            }
            catch (TimeoutException)
            {
                return null;
            }

            return JsonSerializer.Deserialize<TResponse>(replyBody, MethodCallContract.SerializerOptions)
                ?? throw new InvalidOperationException($"The {typeof(TResponse).Name} body is null.");
        }
        finally
        {
            _pending.TryRemove(correlationId, out _);
        }
    }

    // SDS-MLD-11 — Default exchange, routing key the device's queue, ReplyTo and CorrelationId
    private async Task PublishAsync(string queue, string correlationId, byte[] body, CancellationToken cancellationToken)
    {
        await _channelLock.WaitAsync(cancellationToken);
        try
        {
            var channel = await OpenAsync(cancellationToken);
            var properties = new BasicProperties
            {
                ReplyTo = _replyQueue,
                CorrelationId = correlationId,
                ContentType = MethodCallContract.ContentType,
            };
            await channel.BasicPublishAsync(
                string.Empty, queue, mandatory: false, properties, body.AsMemory(), cancellationToken);
        }
        finally
        {
            _channelLock.Release();
        }
    }

    // SDS-MLD-11 — Open once: connection, channel, broker-named reply queue
    private async Task<IChannel> OpenAsync(CancellationToken cancellationToken)
    {
        if (_channel is not null)
        {
            return _channel;
        }

        var connection = await BrokerConnection.CreateFactory(options.Value).CreateConnectionAsync(cancellationToken);
        try
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            var queue = await channel.QueueDeclareAsync(
                string.Empty, durable: false, exclusive: true, autoDelete: true, cancellationToken: cancellationToken);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += OnReplyAsync;
            await channel.BasicConsumeAsync(queue.QueueName, autoAck: true, consumer, cancellationToken);
            _replyQueue = queue.QueueName;
            _connection = connection;
            _channel = channel;
            return channel;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    // SDS-MLD-11 — Complete the pending call by CorrelationId, ignore others
    private Task OnReplyAsync(object sender, BasicDeliverEventArgs args)
    {
        if (args.BasicProperties.CorrelationId is { } correlationId && _pending.TryGetValue(correlationId, out var reply))
        {
            reply.TrySetResult(args.Body.ToArray());
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    // SDS-MLD-11 — Close the channel and connection when the host stops
    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _channelLock.Dispose();
    }
}
