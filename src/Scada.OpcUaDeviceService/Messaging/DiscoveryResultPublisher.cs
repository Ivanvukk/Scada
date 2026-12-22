using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Nodes;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes <see cref="DiscoveryResultMessage"/> to the RabbitMQ broker after each completed discovery.
/// Connects in the background and retries until the broker is reachable. Messages are dropped while it is not.
/// </summary>
// SDS-CMP-41, SDS-CMP-43 — Discovery result publisher
public sealed class DiscoveryResultPublisher(
    IOptions<RabbitMqOptions> options,
    TimeProvider timeProvider,
    ILogger<DiscoveryResultPublisher> logger) : BackgroundService
{
    // Discoveries of several sessions never publish on the one RabbitMQ channel at the same time.
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    /// <summary>
    /// Builds the message of one discovery result.
    /// </summary>
    /// <param name="deviceId">Id of the served device.</param>
    /// <param name="timestamp">UTC time at which the discovery completed.</param>
    /// <param name="profile">Interface profile of the device.</param>
    /// <param name="result">The discovery result.</param>
    /// <param name="analogItems">Analog items of the active tags of the session.</param>
    /// <returns>The message with the complete result for the device.</returns>
    // SDS-CMP-124, SDS-CMP-55 — Message from the discovery result and analog items
    internal static DiscoveryResultMessage CreateMessage(Guid deviceId, DateTime timestamp, InterfaceProfile profile, DiscoveryResult result,
        IReadOnlyList<AnalogItem> analogItems)
    {
        var interfaces = new List<DiscoveredInterface>(result.Interfaces.Count);
        foreach (var info in result.Interfaces)
        {
            // SDS-CMP-122 — Identification members named in camelCase (ADR-0002)
            var identification = new Dictionary<string, object?>(info.Identification.Count, StringComparer.Ordinal);
            foreach (var (name, value) in info.Identification)
            {
                identification[JsonNamingPolicy.CamelCase.ConvertName(name)] = value;
            }

            // SDS-CMP-164 — Variables mapped one to one
            var variables = new List<DiscoveredVariable>(info.Variables.Count);
            foreach (var variable in info.Variables)
            {
                variables.Add(new DiscoveredVariable(variable.Component, variable.Name, variable.Address, variable.DataType));
            }

            // SDS-CMP-122, SDS-CMP-124 — Placeholder dictionaries keyed by container BrowseName
            interfaces.Add(new DiscoveredInterface(info.Name, identification, info.Placeholders, info.NestedPlaceholders) { Variables = variables });
        }

        // SDS-CMP-121 — Facets as the list of facet URIs
        var facets = new List<string>(result.Facets);
        // SDS-OPC-375 — Internal analog items mapped to the wire type
        var discoveredAnalogItems = new List<DiscoveredAnalogItem>(analogItems.Count);
        foreach (var item in analogItems)
        {
            discoveredAnalogItems.Add(ToDiscoveredAnalogItem(item));
        }

        // SDS-CMP-55, SDS-CMP-123 — analogItems handed over by AddTagAsync
        return new DiscoveryResultMessage(deviceId, timestamp, profile, facets, interfaces, discoveredAnalogItems);
    }

    // SDS-OPC-375 — Wire analog item from the internal record
    private static DiscoveredAnalogItem ToDiscoveredAnalogItem(AnalogItem item)
        => new(item.TagId,
            item.EngineeringUnits is { } units ? new DiscoveredEngineeringUnits(units.DisplayName, units.UnitId) : null,
            item.EuRange is { } range ? new DiscoveredRange(range.Low, range.High) : null);

    /// <summary>
    /// Publishes one discovery result, or drops it while the broker connection is not open.
    /// </summary>
    /// <param name="deviceId">Id of the served device.</param>
    /// <param name="profile">Interface profile of the device.</param>
    /// <param name="result">The completed discovery result.</param>
    /// <param name="analogItems">Analog items of the active tags of the session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-CMP-41, SDS-CMP-43 — Transient publish to scada.device-discovery, dropped while down
    internal async ValueTask PublishAsync(Guid deviceId, InterfaceProfile profile, DiscoveryResult result, IReadOnlyList<AnalogItem> analogItems,
        CancellationToken cancellationToken)
    {
        var channel = Volatile.Read(ref _channel);
        // SDS-CMP-43 — Drop the message while the broker connection is not open
        if (Volatile.Read(ref _connection) is not { IsOpen: true } || channel is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var message = CreateMessage(deviceId, now.UtcDateTime, profile, result, analogItems);
        await _channelLock.WaitAsync(cancellationToken);
        try
        {
            await channel.BasicPublishAsync(
                BrokerContracts.DeviceDiscoveryExchange,
                MessageContracts.DeviceDiscoveryRoutingKey(deviceId),
                mandatory: false,
                // SDS-CMP-43 — Delivery mode 1
                MessageContracts.TransientJson(now),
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
            ex => logger.LogError(ex, "Connecting the discovery result publisher to the message broker failed, retrying in {Delay} ms",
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
            // SDS-CMP-41, SDS-CMP-120 — Declare scada.device-discovery as a durable topic exchange
            await channel.ExchangeDeclareAsync(
                BrokerContracts.DeviceDiscoveryExchange,
                BrokerContracts.DeviceDiscoveryExchangeType,
                durable: BrokerContracts.DeviceDiscoveryExchangeDurable,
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
            logger.LogError(ex, "Closing the discovery result publisher connection failed");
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
