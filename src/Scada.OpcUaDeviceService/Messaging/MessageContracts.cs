using System.Text.Json;
using RabbitMQ.Client;
using Scada.Domain.Devices;

namespace Scada.OpcUaDeviceService.Messaging;

// Every broker name, message type, and serializer setting of the service lives in this file (ADR-0002, section 6).

/// <summary>
/// Broker names of the value-changed message contract.
/// </summary>
public static class MessageContracts
{
    /// <summary>
    /// Exchange that receives every value-changed message.
    /// </summary>
    // SDS-OPC-96 — Topic exchange scada.tag-values
    public const string TagValuesExchange = "scada.tag-values";

    /// <summary>
    /// Exchange type of <see cref="TagValuesExchange"/>.
    /// </summary>
    // SDS-OPC-249 — Exchange type topic
    public const string TagValuesExchangeType = "topic";

    /// <summary>
    /// Whether <see cref="TagValuesExchange"/> is declared durable.
    /// </summary>
    // SDS-OPC-249 — Durable exchange
    public const bool TagValuesExchangeDurable = true;

    private const string TagValueRoutingKeyPrefix = "tag.";

    /// <summary>
    /// Returns the routing key of a value-changed message for one tag.
    /// </summary>
    /// <param name="tagId">Id of the tag.</param>
    // SDS-OPC-96 — Routing key tag.{TagId}
    public static string TagValueRoutingKey(Guid tagId) => string.Concat(TagValueRoutingKeyPrefix, tagId.ToString("D"));

    private const string DeviceQueuePrefix = "scada.device.";

    /// <summary>
    /// Returns the queue from which the service consumes configuration changes and start and stop commands.
    /// </summary>
    /// <param name="deviceId">Id of the served device, from config key <c>Device:Id</c>.</param>
    // SDS-OPC-29 — Queue scada.device.{Device:Id}
    public static string DeviceQueue(Guid deviceId) => string.Concat(DeviceQueuePrefix, deviceId.ToString("D"));

    /// <summary>
    /// Whether the queue of <see cref="DeviceQueue"/> is declared durable, so a command survives a service restart.
    /// </summary>
    // SDS-OPC-274 — Durable command queue
    public const bool DeviceQueueDurable = true;

    /// <summary>
    /// AMQP <c>type</c> property of a device configuration change message.
    /// </summary>
    // SDS-OPC-29, SDS-OPC-273 — Message name DeviceConfigurationChanged
    public const string DeviceConfigMessageType = "DeviceConfigurationChanged";

    /// <summary>
    /// AMQP <c>type</c> property of a tag configuration change message.
    /// </summary>
    // SDS-OPC-29, SDS-OPC-273 — Message name TagConfigurationChanged
    public const string TagConfigMessageType = "TagConfigurationChanged";

    /// <summary>
    /// AMQP <c>type</c> property of a start command.
    /// </summary>
    // SDS-OPC-29, SDS-OPC-273 — Message name StartDevice
    public const string StartMessageType = "StartDevice";

    /// <summary>
    /// AMQP <c>type</c> property of a stop command.
    /// </summary>
    // SDS-OPC-29, SDS-OPC-273 — Message name StopDevice
    public const string StopMessageType = "StopDevice";

    /// <summary>
    /// Exchange that receives every device state message.
    /// </summary>
    // SDS-OPC-131 — Topic exchange scada.device-state
    public const string DeviceStateExchange = "scada.device-state";

    /// <summary>
    /// Exchange type of <see cref="DeviceStateExchange"/>.
    /// </summary>
    // SDS-OPC-271 — Exchange type topic
    public const string DeviceStateExchangeType = "topic";

    /// <summary>
    /// Whether <see cref="DeviceStateExchange"/> is declared durable.
    /// </summary>
    // SDS-OPC-271 — Durable exchange
    public const bool DeviceStateExchangeDurable = true;

    private const string DeviceStateRoutingKeyPrefix = "device.";

    /// <summary>
    /// Returns the routing key of a device state message for one device.
    /// </summary>
    /// <param name="deviceId">Id of the served device.</param>
    // SDS-OPC-131 — Routing key device.{deviceId}
    public static string DeviceStateRoutingKey(Guid deviceId) => string.Concat(DeviceStateRoutingKeyPrefix, deviceId.ToString("D"));

    /// <summary>
    /// Content type of every message body.
    /// </summary>
    // SDS-OPC-97 — UTF-8 JSON bodies
    public const string JsonContentType = "application/json";

    /// <summary>
    /// Creates the AMQP properties of one tag value or device state message: JSON, transient, with its own id and publish time.
    /// </summary>
    /// <param name="publishedAt">Publish time, written as AMQP timestamp in whole Unix seconds.</param>
    /// <returns>New properties for exactly one publish.</returns>
    // SDS-OPC-272, SDS-OPC-299 — Transient JSON with new message-id and publish timestamp
    internal static BasicProperties TransientJson(DateTimeOffset publishedAt) => new()
    {
        ContentType = JsonContentType,
        DeliveryMode = DeliveryModes.Transient,
        MessageId = Guid.NewGuid().ToString("D"),
        Timestamp = new AmqpTimestamp(publishedAt.ToUnixTimeSeconds())
    };
}

/// <summary>
/// Serializer settings shared by every message the service publishes.
/// </summary>
public static class MessageSerializer
{
    /// <summary>
    /// Cached options: camel-case property names, so <see cref="TagValueChanged"/> becomes tagId, value, quality, timestamp.
    /// No enum converter is added, so every enum is written as its integer value.
    /// </summary>
    // SDS-OPC-97, SDS-OPC-243 — Camel-case JSON, enums as integers
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// Body of every command on the device queue. The AMQP <c>type</c> property names the command.
/// </summary>
/// <param name="DeviceId">Id of the device the command is for.</param>
// SDS-OPC-273 — Command body carries only deviceId
public sealed record DeviceCommandMessage(Guid DeviceId);

/// <summary>
/// Device state message sent on every state change and as a heartbeat.
/// </summary>
/// <param name="DeviceId">Id of the served device.</param>
/// <param name="State">Device state, written as its integer value.</param>
/// <param name="ConfigurationOutdated">Whether the device runs on an older configuration after a failed reload.</param>
/// <param name="Timestamp">UTC time of the state change or heartbeat.</param>
// SDS-OPC-244 — Body deviceId, state as integer, configurationOutdated, timestamp
public sealed record DeviceStateMessage(Guid DeviceId, DeviceState State, bool ConfigurationOutdated, DateTime Timestamp);
