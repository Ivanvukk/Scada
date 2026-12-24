using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.Messaging;

namespace Scada.ManagementService.Messaging;

/// <summary>
/// Outcome of one method call: the device reply, or no reply in time.
/// </summary>
/// <param name="Reply">The device reply, or <c>null</c> when no reply came in time.</param>
// SDS-JOB-51 — Reply or the outcome NoReply
internal readonly record struct JobCallOutcome(MethodCallResponse? Reply)
{
    /// <summary>The outcome when no reply came in time.</summary>
    public static JobCallOutcome NoReply => default;

    /// <summary>Whether no reply came in time.</summary>
    public bool IsNoReply => Reply is null;
}

/// <summary>
/// Sends method call requests to the call queue of a device and waits for the reply on its own reply queue.
/// </summary>
// SDS-JOB-48 — Method call client on one kept broker connection
internal sealed class JobCallClient(IOptions<RabbitMqOptions> options, TimeProvider timeProvider) : IAsyncDisposable
{
    /// <summary>Time the client waits for a reply.</summary>
    // SDS-JOB-51 — Reply wait of 10 s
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
    /// <returns>The reply, or <see cref="JobCallOutcome.NoReply"/> after <see cref="ReplyTimeout"/>.</returns>
    // SDS-JOB-50, SDS-JOB-51, SDS-JOB-52, SDS-JOB-53 — Publish, wait 10 s, remove the pending call
    public async Task<JobCallOutcome> CallAsync(Guid deviceId, MethodCallRequest request, CancellationToken cancellationToken)
    {
        var correlationId = Guid.NewGuid().ToString("D");
        var reply = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[correlationId] = reply;
        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(request, MethodCallContract.SerializerOptions);
            await PublishAsync(deviceId, correlationId, body, cancellationToken);

            byte[] replyBody;
            try
            {
                replyBody = await reply.Task.WaitAsync(ReplyTimeout, timeProvider, cancellationToken);
            }
            catch (TimeoutException)
            {
                return JobCallOutcome.NoReply;
            }

            return new JobCallOutcome(JsonSerializer.Deserialize<MethodCallResponse>(replyBody, MethodCallContract.SerializerOptions)
                ?? throw new InvalidOperationException("The method call reply body is null."));
        }
        finally
        {
            _pending.TryRemove(correlationId, out _);
        }
    }

    // SDS-JOB-50 — Default exchange, routing key the call queue, ReplyTo and CorrelationId
    private async Task PublishAsync(Guid deviceId, string correlationId, byte[] body, CancellationToken cancellationToken)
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
                string.Empty, MethodCallContract.CallQueue(deviceId), mandatory: false, properties, body.AsMemory(), cancellationToken);
        }
        finally
        {
            _channelLock.Release();
        }
    }

    // SDS-JOB-48, SDS-JOB-49 — Open once: connection, channel, broker-named reply queue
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

    // SDS-JOB-49, SDS-JOB-52 — Complete the pending call by CorrelationId, ignore others
    private Task OnReplyAsync(object sender, BasicDeliverEventArgs args)
    {
        if (args.BasicProperties.CorrelationId is { } correlationId && _pending.TryGetValue(correlationId, out var reply))
        {
            reply.TrySetResult(args.Body.ToArray());
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    // SDS-JOB-54 — Close the channel and connection when the host stops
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
