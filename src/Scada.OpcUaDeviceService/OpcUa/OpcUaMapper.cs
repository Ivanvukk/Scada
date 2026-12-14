using Opc.Ua;
using Opc.Ua.Client;
using Scada.Domain.Devices;
using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Converts between OPC UA SDK types and Scada domain types.
/// </summary>
public static class OpcUaMapper
{
    /// <summary>
    /// Maps an OPC UA status code to tag quality.
    /// </summary>
    // SDS-OPC-78 — Good, Uncertain, every other code Bad
    public static Quality ToQuality(StatusCode statusCode)
    {
        if (StatusCode.IsGood(statusCode))
        {
            return Quality.Good;
        }

        return StatusCode.IsUncertain(statusCode) ? Quality.Uncertain : Quality.Bad;
    }

    /// <summary>
    /// Maps a domain security mode to the OPC UA message security mode.
    /// </summary>
    public static MessageSecurityMode ToMessageSecurityMode(OpcUaSecurityMode mode) => mode switch
    {
        OpcUaSecurityMode.None => MessageSecurityMode.None,
        OpcUaSecurityMode.Sign => MessageSecurityMode.Sign,
        OpcUaSecurityMode.SignAndEncrypt => MessageSecurityMode.SignAndEncrypt,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
    };

    /// <summary>
    /// Maps the OPC UA session connection state to the device state.
    /// </summary>
    // SDS-OPC-126 — Reconnecting and Failover to Reconnecting, Disconnected to Faulted
    public static DeviceState ToDeviceState(ConnectionState state) => state switch
    {
        ConnectionState.Connecting => DeviceState.Connecting,
        ConnectionState.Connected => DeviceState.Connected,
        ConnectionState.Reconnecting or ConnectionState.Failover => DeviceState.Reconnecting,
        ConnectionState.Disconnected => DeviceState.Faulted,
        _ => DeviceState.Stopped
    };
}
