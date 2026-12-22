namespace Scada.Messaging;

/// <summary>
/// Broker names, and the message types of configuration changes and start and stop commands, that both services use (ADR-0002, section 6).
/// </summary>
// SDS-MD-30 — Shared broker contracts
public static class BrokerContracts
{
    /// <summary>
    /// Prefix of every device queue name.
    /// </summary>
    // SDS-OPC-29, SDS-MD-30 — Queue prefix scada.device.
    public const string DeviceQueuePrefix = "scada.device.";

    /// <summary>
    /// Returns the queue from which the service consumes configuration changes and start and stop commands.
    /// </summary>
    /// <param name="deviceId">Id of the served device, from config key <c>Device:Id</c>.</param>
    // SDS-OPC-29 — Queue scada.device.{Device:Id}
    public static string DeviceQueue(Guid deviceId) => string.Concat(DeviceQueuePrefix, deviceId.ToString("D"));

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
    /// Exchange that receives every discovery result message (ADR-0002 amendment 11).
    /// </summary>
    // SDS-CMP-41, SDS-CMP-120, SDS-MD-36 — Topic exchange scada.device-discovery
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
    /// Queue from which the ManagementService consumes discovery result messages (ADR-0002 amendment 14).
    /// </summary>
    // SDS-MD-36 — Queue scada.management.device-discovery
    public const string ManagementDiscoveryQueue = "scada.management.device-discovery";

    /// <summary>
    /// Binding key of <see cref="ManagementDiscoveryQueue"/> on <see cref="DeviceDiscoveryExchange"/>: every device.
    /// </summary>
    // SDS-MD-29 — Binding key device.*
    public const string ManagementDiscoveryBindingKey = "device.*";
}
