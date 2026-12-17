namespace Scada.Domain.Devices;

/// <summary>
/// Defines the runtime state of a device connection (DeviceService state machine).
/// </summary>
public enum DeviceState
{
    /// <summary>
    /// Device is not running.
    /// </summary>
    Stopped,

    /// <summary>
    /// Device is establishing a connection to the data source.
    /// </summary>
    Connecting,

    /// <summary>
    /// Device is connected and receiving data.
    /// </summary>
    Connected,

    /// <summary>
    /// Device failed and will retry after a delay.
    /// </summary>
    // SDS-OPC-318 — Reconnecting dropped, Faulted keeps the value 4
    Faulted = 4,

    /// <summary>
    /// Configuration is invalid, so the device does not connect until a valid configuration is received.
    /// </summary>
    // SDS-OPC-202, SDS-OPC-225, SDS-OPC-318 — Misconfigured appended after Faulted, value 5
    Misconfigured = 5
}
