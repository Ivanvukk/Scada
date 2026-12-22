using System.Threading.Channels;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Calling;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Consumes the method call requests of the served device from the broker while <see cref="SetActive"/> last passed <c>true</c>,
/// hands each one to <see cref="MethodCallHandler"/>, and sends its reply to the request's <c>reply-to</c>.
/// </summary>
// SDS-CMP-70 — Call queue consumer with replies (ADR-0002)
public sealed class MethodCallConsumer : RequestQueueConsumer<MethodCallRequest, MethodCallResponse>
{
    private readonly MethodCallHandler _handler;
    // SDS-CMP-07 — Latest active flag from the worker
    private readonly Channel<bool> _active = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = false });

    /// <summary>
    /// Creates the consumer, which connects to <see cref="RabbitMqOptions.Uri"/>.
    /// </summary>
    public MethodCallConsumer(
        IOptions<RabbitMqOptions> options,
        IConfiguration configuration,
        MethodCallHandler handler,
        TimeProvider timeProvider,
        ILogger<MethodCallConsumer> logger)
        : this(cancellationToken => BrokerConnection.CreateFactory(options.Value).CreateConnectionAsync(cancellationToken), configuration, handler, timeProvider, logger)
    {
    }

    /// <summary>
    /// Creates the consumer with its own way to open the broker connection. For tests only.
    /// </summary>
    internal MethodCallConsumer(
        Func<CancellationToken, Task<IConnection>> connect,
        IConfiguration configuration,
        MethodCallHandler handler,
        TimeProvider timeProvider,
        ILogger<MethodCallConsumer> logger)
        : base(connect, configuration, timeProvider, logger, "method call")
    {
        _handler = handler;
    }

    /// <summary>
    /// Starts or stops consuming the call queue. Returns at once.
    /// </summary>
    /// <param name="active"><c>true</c> to declare and consume the queue, <c>false</c> to close its connection.</param>
    // SDS-CMP-07 — Worker starts and stops the call queue
    internal void SetActive(bool active) => _active.Writer.TryWrite(active);

    /// <summary>
    /// Active flag passed to <see cref="SetActive"/> and not yet read by the consumer, <c>null</c> when none. For tests only.
    /// </summary>
    internal bool? PendingActive => _active.Reader.TryPeek(out var active) ? active : null;

    /// <inheritdoc />
    // SDS-CMP-07 — Consume only while active, close the connection otherwise
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (TryReadQueue() is not { } queue)
        {
            return;
        }

        CancellationTokenSource? run = null;
        var running = Task.CompletedTask;
        try
        {
            await foreach (var active in _active.Reader.ReadAllAsync(stoppingToken))
            {
                if (active == (run is not null))
                {
                    continue;
                }

                if (active)
                {
                    run = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    running = RunAsync(queue, run.Token);
                    continue;
                }

                await run!.CancelAsync();
                await running;
                run.Dispose();
                run = null;
                // An exclusive queue is deleted with the connection that declared it.
                await CloseConnectionAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host stops: StopAsync closes the connection.
        }
        finally
        {
            await running;
            run?.Dispose();
        }
    }

    // SDS-CMP-70 — Queue scada.device.{Device:Id}.call, non-durable and exclusive
    private protected override (string Name, bool Durable, bool Exclusive) Queue(Guid deviceId)
        => (MessageContracts.CallQueue(deviceId), MessageContracts.CallQueueDurable, MessageContracts.CallQueueExclusive);

    private protected override void Handle(MethodCallRequest request, Func<MethodCallResponse, Task> reply) => _handler.Handle(request, reply);
}
