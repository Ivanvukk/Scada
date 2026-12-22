using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Writing;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Consumes the write requests of the served device from the broker, hands each one to <see cref="WriteRequestHandler"/>,
/// and sends its reply to the request's <c>reply-to</c> with the request's <c>correlation-id</c>.
/// </summary>
// SDS-OPC-106 — Write queue consumer with replies (ADR-0002)
public sealed class WriteRequestConsumer : RequestQueueConsumer<WriteValueRequest, WriteValueResponse>
{
    private readonly WriteRequestHandler _handler;

    /// <summary>
    /// Creates the consumer, which connects to <see cref="RabbitMqOptions.Uri"/>.
    /// </summary>
    // SDS-OPC-336, SDS-OPC-349 — Recovering connection with a 10 s heartbeat
    public WriteRequestConsumer(
        IOptions<RabbitMqOptions> options,
        IConfiguration configuration,
        WriteRequestHandler handler,
        TimeProvider timeProvider,
        ILogger<WriteRequestConsumer> logger)
        : this(cancellationToken => BrokerConnection.CreateFactory(options.Value).CreateConnectionAsync(cancellationToken), configuration, handler, timeProvider, logger)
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
        : base(connect, configuration, timeProvider, logger, "write")
    {
        _handler = handler;
    }

    // SDS-OPC-106, SDS-OPC-282 — Queue scada.device.{Device:Id}.write, non-durable and exclusive
    private protected override (string Name, bool Durable, bool Exclusive) Queue(Guid deviceId)
        => (MessageContracts.WriteQueue(deviceId), MessageContracts.WriteQueueDurable, MessageContracts.WriteQueueExclusive);

    private protected override void Handle(WriteValueRequest request, Func<WriteValueResponse, Task> reply) => _handler.Handle(request, reply);
}
