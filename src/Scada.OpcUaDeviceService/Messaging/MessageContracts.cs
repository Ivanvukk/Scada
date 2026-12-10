using System.Text.Json;

namespace Scada.OpcUaDeviceService.Messaging;

// Every broker name, message type, and serializer setting of the service lives in this file (SDS Q-14 open).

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
    /// AMQP <c>type</c> property of a device configuration change message.
    /// </summary>
    // SDS-OPC-29 — Device-config message type
    public const string DeviceConfigMessageType = "device-config";

    /// <summary>
    /// AMQP <c>type</c> property of a tag configuration change message.
    /// </summary>
    // SDS-OPC-29 — Tag-config message type
    public const string TagConfigMessageType = "tag-config";

    /// <summary>
    /// AMQP <c>type</c> property of a start command.
    /// </summary>
    // SDS-OPC-29 — Start message type
    public const string StartMessageType = "start";

    /// <summary>
    /// AMQP <c>type</c> property of a stop command.
    /// </summary>
    // SDS-OPC-29 — Stop message type
    public const string StopMessageType = "stop";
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
