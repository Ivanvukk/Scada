using System.Text.Json;
using System.Text.Json.Nodes;
using RabbitMQ.Client;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.OpcUa;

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

    private const string WriteQueueSuffix = ".write";

    /// <summary>
    /// Returns the queue from which the service consumes write requests.
    /// </summary>
    /// <param name="deviceId">Id of the served device, from config key <c>Device:Id</c>.</param>
    // SDS-OPC-106 — Queue scada.device.{Device:Id}.write
    public static string WriteQueue(Guid deviceId) => string.Concat(DeviceQueuePrefix, deviceId.ToString("D"), WriteQueueSuffix);

    /// <summary>
    /// Whether the queue of <see cref="WriteQueue"/> is declared durable. A write after a restart would miss the reply deadline.
    /// </summary>
    // SDS-OPC-282 — Non-durable write queue
    public const bool WriteQueueDurable = false;

    /// <summary>
    /// Whether the queue of <see cref="WriteQueue"/> is declared exclusive to the service's connection.
    /// RabbitMQ 4 refuses a non-durable queue that is not exclusive (deprecated feature <c>transient_nonexcl_queues</c>).
    /// </summary>
    // SDS-OPC-282 — Non-durable queue must be exclusive on RabbitMQ 4
    public const bool WriteQueueExclusive = true;

    private const string CallQueueSuffix = ".call";

    /// <summary>
    /// Returns the queue from which the service consumes method call requests.
    /// </summary>
    /// <param name="deviceId">Id of the served device, from config key <c>Device:Id</c>.</param>
    // SDS-CMP-70 — Queue scada.device.{Device:Id}.call
    public static string CallQueue(Guid deviceId) => string.Concat(DeviceQueuePrefix, deviceId.ToString("D"), CallQueueSuffix);

    /// <summary>
    /// Whether the queue of <see cref="CallQueue"/> is declared durable.
    /// </summary>
    // SDS-CMP-70 — Non-durable call queue
    public const bool CallQueueDurable = false;

    /// <summary>
    /// Whether the queue of <see cref="CallQueue"/> is declared exclusive to the service's connection.
    /// </summary>
    // SDS-CMP-70 — Exclusive call queue, as the write queue
    public const bool CallQueueExclusive = true;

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
    /// Exchange that receives every discovery result message (ADR-0002 amendment 11).
    /// </summary>
    // SDS-CMP-41, SDS-CMP-120 — Topic exchange scada.device-discovery
    public const string DeviceDiscoveryExchange = "scada.device-discovery";

    /// <summary>
    /// Exchange type of <see cref="DeviceDiscoveryExchange"/>.
    /// </summary>
    // SDS-CMP-120 — Exchange type topic
    public const string DeviceDiscoveryExchangeType = "topic";

    /// <summary>
    /// Whether <see cref="DeviceDiscoveryExchange"/> is declared durable.
    /// </summary>
    // SDS-CMP-120 — Durable exchange
    public const bool DeviceDiscoveryExchangeDurable = true;

    /// <summary>
    /// Returns the routing key of a discovery result message for one device.
    /// </summary>
    /// <param name="deviceId">Id of the served device.</param>
    // SDS-CMP-41 — Routing key device.{deviceId}
    public static string DeviceDiscoveryRoutingKey(Guid deviceId) => string.Concat(DeviceStateRoutingKeyPrefix, deviceId.ToString("D"));

    /// <summary>
    /// Exchange that receives every event message (ADR-0002 amendment 12).
    /// </summary>
    // SDS-CMP-126 — Topic exchange scada.device-events
    public const string DeviceEventsExchange = "scada.device-events";

    /// <summary>
    /// Exchange type of <see cref="DeviceEventsExchange"/>.
    /// </summary>
    // SDS-CMP-126 — Exchange type topic
    public const string DeviceEventsExchangeType = "topic";

    /// <summary>
    /// Whether <see cref="DeviceEventsExchange"/> is declared durable.
    /// </summary>
    // SDS-CMP-126 — Durable exchange
    public const bool DeviceEventsExchangeDurable = true;

    /// <summary>
    /// Returns the routing key of an event message for one device.
    /// </summary>
    /// <param name="deviceId">Id of the served device.</param>
    // SDS-CMP-126 — Routing key device.{deviceId}
    public static string DeviceEventsRoutingKey(Guid deviceId) => string.Concat(DeviceStateRoutingKeyPrefix, deviceId.ToString("D"));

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

/// <summary>
/// Discovery result message, sent after each completed discovery with the complete result for the device (ADR-0002 amendment 11).
/// The body is the same for every companion profile.
/// </summary>
/// <param name="DeviceId">Id of the served device.</param>
/// <param name="Timestamp">UTC time at which the discovery completed.</param>
/// <param name="Profile">Interface profile of the device, written as its integer value.</param>
/// <param name="Facets">Facet profile URIs of the companion profile that the server lists in ServerProfileArray.</param>
/// <param name="Interfaces">Every Interface found.</param>
/// <param name="AnalogItems">Every active tag whose node is an analog item.</param>
// SDS-CMP-120, SDS-CMP-121 — Body deviceId, timestamp, profile, facets, interfaces, analogItems
public sealed record DiscoveryResultMessage(
    Guid DeviceId,
    DateTime Timestamp,
    InterfaceProfile Profile,
    IReadOnlyList<string> Facets,
    IReadOnlyList<DiscoveredInterface> Interfaces,
    IReadOnlyList<DiscoveredAnalogItem> AnalogItems);

/// <summary>
/// One Interface in a <see cref="DiscoveryResultMessage"/>.
/// </summary>
/// <param name="Name">BrowseName of the Interface.</param>
/// <param name="Identification">One member per identification property the server provides, named by its BrowseName in camelCase.</param>
/// <param name="Placeholders">BrowseNames of the present placeholder instances, keyed by container BrowseName as written.</param>
/// <param name="NestedPlaceholders">Nested instances as <c>&lt;instance&gt;/&lt;nested&gt;</c>, keyed by container BrowseName as written.</param>
// SDS-CMP-122 — Interface with placeholders keyed by container BrowseName
public sealed record DiscoveredInterface(
    string Name,
    IReadOnlyDictionary<string, object?> Identification,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Placeholders,
    IReadOnlyDictionary<string, IReadOnlyList<string>> NestedPlaceholders);

/// <summary>
/// One analog item in a <see cref="DiscoveryResultMessage"/>.
/// </summary>
/// <param name="TagId">Id of the tag.</param>
/// <param name="EngineeringUnits">EngineeringUnits of the node, or <c>null</c> when the server does not provide it.</param>
/// <param name="EuRange">EURange of the node, or <c>null</c> when the server does not provide it.</param>
// SDS-CMP-123 — Analog item tagId, engineeringUnits, euRange
public sealed record DiscoveredAnalogItem(Guid TagId, DiscoveredEngineeringUnits? EngineeringUnits, DiscoveredRange? EuRange);

/// <summary>
/// EngineeringUnits of an analog item.
/// </summary>
/// <param name="DisplayName">Display name of the unit.</param>
/// <param name="UnitId">Unit id of the unit.</param>
// SDS-CMP-123 — Engineering units displayName, unitId
public sealed record DiscoveredEngineeringUnits(string DisplayName, int UnitId);

/// <summary>
/// EURange of an analog item.
/// </summary>
/// <param name="Low">Low limit.</param>
/// <param name="High">High limit.</param>
// SDS-CMP-123 — Range low, high
public sealed record DiscoveredRange(double Low, double High);

/// <summary>
/// Event message, sent for each event or condition received from an Interface (ADR-0002 amendment 12).
/// </summary>
/// <param name="DeviceId">Id of the served device.</param>
/// <param name="InterfaceName">BrowseName of the Interface whose event item received the event.</param>
/// <param name="EventId">OPC UA EventId as base64.</param>
/// <param name="EventType">NodeId of the event type in <c>nsu=</c> form.</param>
/// <param name="EventTypeName">BrowseName of the event type.</param>
/// <param name="Time">UTC time of the event.</param>
/// <param name="Severity">OPC UA severity from 1 to 1000.</param>
/// <param name="Message">Text of the event message, or <c>null</c> when the server sends none.</param>
/// <param name="SourceName">SourceName field, or <c>null</c> when the server sends none.</param>
/// <param name="ConditionId">NodeId of the condition instance in <c>nsu=</c> form, or <c>null</c> for an event that is no Condition.</param>
// SDS-CMP-125 — Body of ADR-0002 amendment 12
public sealed record EventMessage(
    Guid DeviceId,
    string InterfaceName,
    string EventId,
    string EventType,
    string EventTypeName,
    DateTime Time,
    ushort Severity,
    string? Message,
    string? SourceName,
    string? ConditionId);

/// <summary>
/// Write request from TagService on the write queue of the device.
/// </summary>
/// <param name="TagId">Id of the tag to write.</param>
/// <param name="Value">JSON value to write: a number, a boolean, or a string.</param>
/// <param name="RequestTimestamp">UTC time at which the requester created the request.</param>
// SDS-OPC-106 — Body tagId, value, requestTimestamp (ADR-0002)
public sealed record WriteValueRequest(Guid TagId, JsonElement Value, DateTime RequestTimestamp);

/// <summary>
/// Reply to one write request, sent to its <c>reply-to</c> with its <c>correlation-id</c>.
/// </summary>
/// <param name="Result">Kind of the reply, written as its integer value.</param>
/// <param name="StatusCode">Server status code when <paramref name="Result"/> is <see cref="WriteResult.ServerStatus"/>, otherwise <c>null</c>.</param>
/// <param name="Reason">Rejection reason when <paramref name="Result"/> is <see cref="WriteResult.Rejected"/>, otherwise <c>null</c>.</param>
// SDS-OPC-118 — Body result, statusCode, reason (ADR-0002)
public sealed record WriteValueResponse(WriteResult Result, uint? StatusCode, WriteRejectReason? Reason)
{
    /// <summary>
    /// Returns the reply that carries the server's status code.
    /// </summary>
    /// <param name="statusCode">Status code the server returned.</param>
    public static WriteValueResponse ServerStatus(uint statusCode) => new(WriteResult.ServerStatus, statusCode, null);

    /// <summary>
    /// Returns the reply that rejects the request.
    /// </summary>
    /// <param name="reason">Why the request was rejected.</param>
    public static WriteValueResponse Rejected(WriteRejectReason reason) => new(WriteResult.Rejected, null, reason);

    /// <summary>
    /// The reply for a sent write without a server result by the write cutoff.
    /// </summary>
    // SDS-OPC-223 — Outcome unknown carries no reason and no status code
    public static WriteValueResponse OutcomeUnknown { get; } = new(WriteResult.OutcomeUnknown, null, null);
}

/// <summary>
/// Kind of a write reply. The numbers are the wire values of <c>result</c>.
/// </summary>
// SDS-OPC-118, SDS-OPC-223 — Server status, rejection, or outcome unknown
public enum WriteResult
{
    /// <summary>The server returned a status code.</summary>
    ServerStatus = 0,

    /// <summary>The service rejected the request without writing.</summary>
    Rejected = 1,

    /// <summary>The value may or may not have been written.</summary>
    OutcomeUnknown = 2
}

/// <summary>
/// Why a write request was rejected. The numbers are the wire values of <c>reason</c>.
/// </summary>
// SDS-OPC-275 — Wire numbers of the rejection reasons
public enum WriteRejectReason
{
    /// <summary>The tag is not in the loaded configuration.</summary>
    UnknownTag = 0,

    /// <summary>The tag is disabled.</summary>
    TagDisabled = 1,

    /// <summary>The tag is an Input tag.</summary>
    InputTag = 2,

    /// <summary>The tag has read-only data access.</summary>
    ReadOnly = 3,

    /// <summary>The device is not Connected.</summary>
    NotConnected = 4,

    /// <summary>The request age exceeds 5000 ms.</summary>
    RequestTooOld = 5,

    /// <summary>The value cannot be converted to the server data type.</summary>
    ConversionFailed = 6,

    /// <summary>The value lies outside the range of the server data type.</summary>
    OutOfRange = 7,

    /// <summary>The write was not sent to the server by the write cutoff.</summary>
    Timeout = 8
}

/// <summary>
/// Method call request from TagService on the call queue of the device.
/// </summary>
/// <param name="InterfaceName">BrowseName of the Interface under the DeviceSet.</param>
/// <param name="ObjectPath">Browse path of the object under the Interface, <c>/</c>-separated, empty for the Interface itself.</param>
/// <param name="MethodName">BrowseName of the method.</param>
/// <param name="Inputs">One JSON value per input argument, in order.</param>
/// <param name="RequestTimestamp">UTC time at which the requester created the request. Not checked.</param>
// SDS-CMP-73 — Body interfaceName, objectPath, methodName, inputs, requestTimestamp (ADR-0002)
public sealed record MethodCallRequest(string InterfaceName, string? ObjectPath, string MethodName, IReadOnlyList<JsonElement>? Inputs,
    DateTime RequestTimestamp);

/// <summary>
/// Reply to one method call request, sent to its <c>reply-to</c> with its <c>correlation-id</c>.
/// </summary>
/// <param name="Result">Kind of the reply, written as its integer value.</param>
/// <param name="StatusCode">Server status code when <paramref name="Result"/> is <see cref="MethodCallResult.ServerStatus"/>, otherwise <c>null</c>.</param>
/// <param name="Reason">Rejection reason when <paramref name="Result"/> is <see cref="MethodCallResult.Rejected"/>, otherwise <c>null</c>.</param>
/// <param name="Outputs">Output arguments as JSON when <paramref name="Result"/> is <see cref="MethodCallResult.ServerStatus"/>, otherwise <c>null</c>.</param>
// SDS-CMP-77, SDS-CMP-78, SDS-CMP-83 — Body result, statusCode, reason, outputs (ADR-0002)
public sealed record MethodCallResponse(MethodCallResult Result, uint? StatusCode, MethodCallRejectReason? Reason, IReadOnlyList<JsonNode?>? Outputs)
{
    /// <summary>
    /// Returns the reply that carries the server's status code and the output arguments.
    /// </summary>
    /// <param name="statusCode">Status code the server returned for the call.</param>
    /// <param name="outputs">Output arguments as JSON.</param>
    // SDS-CMP-78 — Server status code with result ServerStatus
    public static MethodCallResponse ServerStatus(uint statusCode, IReadOnlyList<JsonNode?> outputs)
        => new(MethodCallResult.ServerStatus, statusCode, null, outputs);
}

/// <summary>
/// Kind of a method call reply. The numbers are the wire values of <c>result</c>.
/// </summary>
// SDS-CMP-83 — Server status, rejection, or outcome unknown
public enum MethodCallResult
{
    /// <summary>The server returned a status code.</summary>
    ServerStatus = 0,

    /// <summary>The service rejected the request without calling.</summary>
    Rejected = 1,

    /// <summary>The method may or may not have run.</summary>
    OutcomeUnknown = 2
}

/// <summary>
/// Why a method call request was rejected. The numbers are the wire values of <c>reason</c>. Value 1 is reserved.
/// </summary>
// SDS-CMP-83, SDS-CMP-86 — Wire numbers, 1 left to FacetMissing
public enum MethodCallRejectReason
{
    /// <summary>The device is not Connected.</summary>
    NotConnected = 0,

    /// <summary>The method path does not resolve on the server.</summary>
    UnknownMethod = 2,

    /// <summary>An input argument cannot be converted.</summary>
    ConversionFailed = 3
}
