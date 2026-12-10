namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Why <see cref="IOpcUaConnection.Completion"/> completed.
/// </summary>
// SDS-OPC-42 — Completion reason
public enum ConnectionEndReason
{
    /// <summary>
    /// The SDK stopped reconnecting and reported <c>ConnectionState.Disconnected</c>.
    /// </summary>
    Disconnected
}
