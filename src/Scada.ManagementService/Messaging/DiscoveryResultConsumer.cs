using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.ManagementService.Persistence;
using Scada.Messaging;

namespace Scada.ManagementService.Messaging;

/// <summary>
/// Consumes discovery result messages from the broker and stores each as the Machine description of its device.
/// </summary>
// SDS-MD-29 — Discovery result consumer, a hosted service
internal sealed class DiscoveryResultConsumer(
    IOptions<RabbitMqOptions> options,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<DiscoveryResultConsumer> logger) : BackgroundService
{
    private IConnection? _connection;
    private IChannel? _channel;

    /// <summary>
    /// Stores one received message body and tells whether to acknowledge it.
    /// </summary>
    /// <param name="body">Body of the received message.</param>
    /// <param name="deliveryTag">Delivery tag of the message, for the log.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> to acknowledge the message, <c>false</c> to reject it without requeue.</returns>
    internal async Task<bool> HandleAsync(ReadOnlyMemory<byte> body, ulong deliveryTag, CancellationToken cancellationToken)
    {
        DiscoveryResult result;
        try
        {
            result = DiscoveryResultReader.Read(body);
        }
        // SDS-MD-08, SDS-MD-09 — Unreadable: log an Error, reject, store nothing
        catch (Exception ex)
        {
            MachineDescriptionLog.Unreadable(logger, deliveryTag, ex);
            return false;
        }

        // SDS-MD-06 — Own DI scope with a ManagementDbContext per message
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
        try
        {
            // SDS-MD-10 — Query filter hides archived devices
            if (!await db.Devices.AnyAsync(d => d.Id == result.DeviceId, cancellationToken))
            {
                // SDS-MD-11, SDS-MD-12 — Unknown device: log a Warning, acknowledge, store nothing
                MachineDescriptionLog.UnknownDevice(logger, result.DeviceId);
                return true;
            }

            // SDS-MD-13, SDS-MD-20 — Add or replace the Machine description, one save
            var stored = await db.MachineDescriptions.FirstOrDefaultAsync(m => m.DeviceId == result.DeviceId, cancellationToken);
            if (stored is null)
            {
                stored = new MachineDescription { DeviceId = result.DeviceId };
                db.MachineDescriptions.Add(stored);
            }

            stored.ReportTime = result.ReportTime;
            stored.Content = result.Content;
            await db.SaveChangesAsync(cancellationToken);
        }
        // SDS-MD-32 — Failed save: log an Error, reject without requeue
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            MachineDescriptionLog.SaveFailed(logger, result.DeviceId, ex);
            return false;
        }

        // SDS-MD-14 — Acknowledge after the save
        return true;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // SDS-MD-03 — Recovering connection with a 10 s heartbeat
        var factory = BrokerConnection.CreateFactory(options.Value);
        // SDS-MD-03, SDS-MD-34 — Log and retry every 5000 ms, never stop the host
        await BrokerConnection.RetryUntilSucceededAsync(
            ct => ConsumeAsync(factory, ct),
            ex => MachineDescriptionLog.ConsumeFailed(logger, BrokerConnection.RetryDelay.TotalMilliseconds, ex),
            timeProvider,
            stoppingToken);
    }

    // SDS-MD-29 — Declare the exchange and the auto-delete queue, bind device.*
    private async Task ConsumeAsync(ConnectionFactory factory, CancellationToken cancellationToken)
    {
        var connection = await factory.CreateConnectionAsync(cancellationToken);
        try
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            await channel.ExchangeDeclareAsync(
                BrokerContracts.DeviceDiscoveryExchange,
                BrokerContracts.DeviceDiscoveryExchangeType,
                durable: BrokerContracts.DeviceDiscoveryExchangeDurable,
                autoDelete: false,
                cancellationToken: cancellationToken);
            // SDS-MD-29 — Exclusive too: RabbitMQ 4 refuses non-durable shared queues
            await channel.QueueDeclareAsync(
                BrokerContracts.ManagementDiscoveryQueue, durable: false, exclusive: true, autoDelete: true, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(
                BrokerContracts.ManagementDiscoveryQueue,
                BrokerContracts.DeviceDiscoveryExchange,
                BrokerContracts.ManagementDiscoveryBindingKey,
                cancellationToken: cancellationToken);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += OnReceivedAsync;
            // SDS-MD-06 — Manual acknowledgement
            await channel.BasicConsumeAsync(BrokerContracts.ManagementDiscoveryQueue, autoAck: false, consumer, cancellationToken);
            _channel = channel;
            _connection = connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    // SDS-MD-09, SDS-MD-12, SDS-MD-14, SDS-MD-32 — Acknowledge or reject without requeue
    private async Task OnReceivedAsync(object sender, BasicDeliverEventArgs args)
    {
        var channel = ((AsyncEventingBasicConsumer)sender).Channel;
        if (await HandleAsync(args.Body, args.DeliveryTag, args.CancellationToken))
        {
            await channel.BasicAckAsync(args.DeliveryTag, multiple: false, args.CancellationToken);
        }
        else
        {
            await channel.BasicRejectAsync(args.DeliveryTag, requeue: false, args.CancellationToken);
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
    }
}
