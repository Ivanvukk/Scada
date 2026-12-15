using System.Collections.Concurrent;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// A received value-changed message. <see cref="Value"/> stays raw JSON, so the test compares it in the tag's type.
/// </summary>
internal sealed record ReceivedValue(Guid TagId, JsonElement Value, Quality Quality, string Timestamp, DateTimeOffset ReceivedAt);

/// <summary>
/// A received device state message.
/// </summary>
internal sealed record ReceivedState(Guid DeviceId, DeviceState State, bool ConfigurationOutdated, string Timestamp, DateTimeOffset ReceivedAt);

/// <summary>
/// Test consumer on the broker. It reads the value-changed messages of the given tags and the device state messages
/// of one device, each from its own exclusive queue (ADR-0002 names, from <see cref="MessageContracts"/>).
/// </summary>
internal sealed class BrokerConsumer : IAsyncDisposable
{
    private readonly IConnection _connection;
    private readonly IChannel _channel;
    private readonly ConcurrentQueue<ReceivedValue> _values = new();
    private readonly ConcurrentQueue<ReceivedState> _states = new();

    private BrokerConsumer(IConnection connection, IChannel channel)
    {
        _connection = connection;
        _channel = channel;
    }

    /// <summary>Every value-changed message so far, in arrival order.</summary>
    public IReadOnlyList<ReceivedValue> Values => _values.ToArray();

    /// <summary>Every device state message so far, in arrival order.</summary>
    public IReadOnlyList<ReceivedState> States => _states.ToArray();

    /// <summary>Connects and starts consuming before the service starts, so no message is missed.</summary>
    public static async Task<BrokerConsumer> StartAsync(Uri brokerUri, Guid deviceId, IEnumerable<Guid> tagIds,
        CancellationToken cancellationToken = default)
    {
        var connection = await new ConnectionFactory { Uri = brokerUri }.CreateConnectionAsync(cancellationToken);
        var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var consumer = new BrokerConsumer(connection, channel);

        // Same arguments as the service, so a mismatch in type or durability fails here with PRECONDITION_FAILED.
        await channel.ExchangeDeclareAsync(MessageContracts.TagValuesExchange, MessageContracts.TagValuesExchangeType,
            MessageContracts.TagValuesExchangeDurable, autoDelete: false, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(MessageContracts.DeviceStateExchange, MessageContracts.DeviceStateExchangeType,
            MessageContracts.DeviceStateExchangeDurable, autoDelete: false, cancellationToken: cancellationToken);

        var valueQueue = (await channel.QueueDeclareAsync(cancellationToken: cancellationToken)).QueueName;
        foreach (var tagId in tagIds)
        {
            await channel.QueueBindAsync(valueQueue, MessageContracts.TagValuesExchange, MessageContracts.TagValueRoutingKey(tagId),
                cancellationToken: cancellationToken);
        }

        var stateQueue = (await channel.QueueDeclareAsync(cancellationToken: cancellationToken)).QueueName;
        await channel.QueueBindAsync(stateQueue, MessageContracts.DeviceStateExchange, MessageContracts.DeviceStateRoutingKey(deviceId),
            cancellationToken: cancellationToken);

        var values = new AsyncEventingBasicConsumer(channel);
        values.ReceivedAsync += (_, delivery) =>
        {
            using var json = JsonDocument.Parse(delivery.Body);
            var root = json.RootElement;
            consumer._values.Enqueue(new ReceivedValue(
                root.GetProperty("tagId").GetGuid(),
                root.GetProperty("value").Clone(),
                (Quality)root.GetProperty("quality").GetInt32(),
                root.GetProperty("timestamp").GetString() ?? string.Empty,
                DateTimeOffset.UtcNow));
            return Task.CompletedTask;
        };
        await channel.BasicConsumeAsync(valueQueue, autoAck: true, values, cancellationToken);

        var states = new AsyncEventingBasicConsumer(channel);
        states.ReceivedAsync += (_, delivery) =>
        {
            using var json = JsonDocument.Parse(delivery.Body);
            var root = json.RootElement;
            consumer._states.Enqueue(new ReceivedState(
                root.GetProperty("deviceId").GetGuid(),
                (DeviceState)root.GetProperty("state").GetInt32(),
                root.GetProperty("configurationOutdated").GetBoolean(),
                root.GetProperty("timestamp").GetString() ?? string.Empty,
                DateTimeOffset.UtcNow));
            return Task.CompletedTask;
        };
        await channel.BasicConsumeAsync(stateQueue, autoAck: true, states, cancellationToken);

        return consumer;
    }

    /// <summary>Returns the states in arrival order, with heartbeat repeats of the same state collapsed.</summary>
    public IReadOnlyList<DeviceState> StateChanges()
    {
        var changes = new List<DeviceState>();
        foreach (var state in _states)
        {
            if (changes.Count == 0 || changes[^1] != state.State)
            {
                changes.Add(state.State);
            }
        }

        return changes;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _channel.CloseAsync();
        await _channel.DisposeAsync();
        await _connection.CloseAsync();
        await _connection.DisposeAsync();
    }
}
