using System.Collections.Concurrent;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.Domain.Devices;
using Scada.Domain.Tags;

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
/// A received <c>WriteValueResponse</c> (ADR-0002): result ServerStatus 0, Rejected 1, OutcomeUnknown 2.
/// </summary>
internal sealed record WriteReply(int Result, uint? StatusCode, int? Reason, DateTimeOffset ReceivedAt);

/// <summary>
/// Test consumer on the broker. It reads the value-changed messages of the given tags and the device state messages
/// of one device, each from its own exclusive queue, and sends commands to the device. Names are the literal ones of
/// ADR-0002, not the product's constants, so a wrong constant in the product fails here.
/// </summary>
internal sealed class BrokerConsumer : IAsyncDisposable
{
    // ADR-0002, section 2.
    private const string TagValuesExchange = "scada.tag-values";
    private const string DeviceStateExchange = "scada.device-state";
    private const string TopicExchange = "topic";

    /// <summary>ADR-0002 command type of a device configuration change.</summary>
    public const string DeviceConfigurationChanged = "DeviceConfigurationChanged";

    /// <summary>ADR-0002 command type of a tag configuration change.</summary>
    public const string TagConfigurationChanged = "TagConfigurationChanged";

    /// <summary>ADR-0002 start command type.</summary>
    public const string StartDevice = "StartDevice";

    /// <summary>ADR-0002 stop command type.</summary>
    public const string StopDevice = "StopDevice";

    private readonly IConnection _connection;
    private readonly IChannel _channel;
    private readonly ConcurrentQueue<ReceivedValue> _values = new();
    private readonly ConcurrentQueue<ReceivedState> _states = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<WriteReply>> _replies = new();
    private string _replyQueue = string.Empty;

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

        // ADR-0002 arguments (durable topic exchanges), so a mismatch with the service fails here with PRECONDITION_FAILED.
        await channel.ExchangeDeclareAsync(TagValuesExchange, TopicExchange, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(DeviceStateExchange, TopicExchange, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        var valueQueue = (await channel.QueueDeclareAsync(cancellationToken: cancellationToken)).QueueName;
        foreach (var tagId in tagIds)
        {
            await channel.QueueBindAsync(valueQueue, TagValuesExchange, $"tag.{tagId:D}", cancellationToken: cancellationToken);
        }

        var stateQueue = (await channel.QueueDeclareAsync(cancellationToken: cancellationToken)).QueueName;
        await channel.QueueBindAsync(stateQueue, DeviceStateExchange, $"device.{deviceId:D}", cancellationToken: cancellationToken);
        // The durable command queue (ADR-0002), declared here too, so a command sent before the service consumes is kept.
        await channel.QueueDeclareAsync(CommandQueue(deviceId), durable: true, exclusive: false, autoDelete: false,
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

        consumer._replyQueue = (await channel.QueueDeclareAsync(cancellationToken: cancellationToken)).QueueName;
        var replies = new AsyncEventingBasicConsumer(channel);
        replies.ReceivedAsync += (_, delivery) =>
        {
            using var json = JsonDocument.Parse(delivery.Body);
            var root = json.RootElement;
            var reply = new WriteReply(
                root.GetProperty("result").GetInt32(),
                root.TryGetProperty("statusCode", out var code) && code.ValueKind == JsonValueKind.Number ? code.GetUInt32() : null,
                root.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.Number ? reason.GetInt32() : null,
                DateTimeOffset.UtcNow);
            if (delivery.BasicProperties.CorrelationId is { } id && consumer._replies.TryGetValue(id, out var pending))
            {
                pending.TrySetResult(reply);
            }

            return Task.CompletedTask;
        };
        await channel.BasicConsumeAsync(consumer._replyQueue, autoAck: true, replies, cancellationToken);

        return consumer;
    }

    private static string CommandQueue(Guid deviceId) => $"scada.device.{deviceId:D}";

    /// <summary>Sends a command of ADR-0002 type <paramref name="type"/> to the device's command queue through the default exchange.</summary>
    public async Task SendCommandAsync(Guid deviceId, string type, CancellationToken cancellationToken = default)
    {
        var properties = new BasicProperties { Type = type, ContentType = "application/json" };
        var body = JsonSerializer.SerializeToUtf8Bytes(new { deviceId });
        await _channel.BasicPublishAsync(string.Empty, CommandQueue(deviceId), mandatory: false, properties, body, cancellationToken);
    }

    /// <summary>
    /// Sends a <c>WriteValueRequest</c> (ADR-0002) to <c>scada.device.{id}.write</c>, and returns the task of its reply.
    /// </summary>
    /// <param name="deviceId">Device id.</param>
    /// <param name="tagId">Tag to write.</param>
    /// <param name="value">JSON value to write.</param>
    /// <param name="requestTimestamp">Request timestamp, for the request age.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    public async Task<Task<WriteReply>> SendWriteAsync(Guid deviceId, Guid tagId, object? value, DateTimeOffset requestTimestamp,
        CancellationToken cancellationToken = default)
    {
        var correlationId = Guid.NewGuid().ToString("N");
        var pending = new TaskCompletionSource<WriteReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        _replies[correlationId] = pending;
        var properties = new BasicProperties
        {
            Type = "WriteValueRequest",
            ContentType = "application/json",
            CorrelationId = correlationId,
            ReplyTo = _replyQueue
        };
        var body = JsonSerializer.SerializeToUtf8Bytes(new { tagId, value, requestTimestamp = requestTimestamp.UtcDateTime });
        await _channel.BasicPublishAsync(string.Empty, $"scada.device.{deviceId:D}.write", mandatory: false, properties, body, cancellationToken);
        return pending.Task;
    }

    /// <summary>Returns the states in arrival order, with heartbeat repeats of the same state collapsed.</summary>
    public IReadOnlyList<DeviceState> StateChanges() => StateChanges(_states.ToArray());

    /// <summary>Returns the states received from index <paramref name="skip"/> on, with repeats of the same state collapsed.</summary>
    public IReadOnlyList<DeviceState> StateChangesSince(int skip) => StateChanges(_states.Skip(skip).ToArray());

    /// <summary>Whether the received states hold <paramref name="expected"/> in that order, other states in between allowed.</summary>
    public bool HasStatesInOrder(int skip, params DeviceState[] expected)
    {
        var next = 0;
        foreach (var state in _states.Skip(skip))
        {
            if (next < expected.Length && state.State == expected[next])
            {
                next++;
            }
        }

        return next == expected.Length;
    }

    private static List<DeviceState> StateChanges(IEnumerable<ReceivedState> states)
    {
        var changes = new List<DeviceState>();
        foreach (var state in states)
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
