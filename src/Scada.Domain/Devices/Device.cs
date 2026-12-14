using Scada.Domain.Data;

namespace Scada.Domain.Devices;

/// <summary>
/// A data source (PLC, OPC UA server, Modbus device, ...).
/// Holds only what is common to all protocols; protocol-specific settings are
/// stored as JSON in <see cref="Settings"/> and are read only by the DeviceService
/// that runs the device.
/// </summary>
public class Device : Entity
{
    /// <summary>
    /// Unique device name (e.g., "PLC_LINE_01").
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Human-readable description of the device.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Kind of data source. Decides which DeviceService runs the device
    /// and how <see cref="Settings"/> is interpreted.
    /// </summary>
    public DeviceType DeviceType { get; set; }

    /// <summary>
    /// Whether the device should be started.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Delay in milliseconds between reconnect attempts.
    /// </summary>
    // SDS-OPC-16 — Default reconnect period 5000 ms
    public int ReconnectPeriod { get; set; } = 5000;

    /// <summary>
    /// How the device service authenticates to the device.
    /// </summary>
    public DeviceAuthentication Authentication { get; set; } = DeviceAuthentication.None;

    /// <summary>
    /// Reference to the secret used for authentication (user name and password,
    /// or certificate). Secrets are never stored on the device itself.
    /// Required when <see cref="Authentication"/> is not None.
    /// </summary>
    public Guid? CredentialId { get; set; }

    /// <summary>
    /// Protocol-specific settings as a JSON object (e.g., endpoint URL, security mode).
    /// The schema is defined by the DeviceService for <see cref="DeviceType"/>.
    /// Use <see cref="DeviceSettingsSerializer"/> to read and write it.
    /// </summary>
    public string Settings { get; set; } = "{}";
}
