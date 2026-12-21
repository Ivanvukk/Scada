using Opc.Ua;
using Opc.Ua.Client;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa.Security;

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
        // SDS-EMAP-11 — Sign maps to Sign, also on a Basic256 channel
        OpcUaSecurityMode.Sign => MessageSecurityMode.Sign,
        OpcUaSecurityMode.SignAndEncrypt => MessageSecurityMode.SignAndEncrypt,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
    };

    /// <summary>
    /// Reports whether a status code means that the server rejected the user identity.
    /// </summary>
    // SDS-OPC-63 — Status codes of a rejected user identity
    internal static bool IsUserIdentityRejected(StatusCode statusCode)
        => statusCode == StatusCodes.BadUserAccessDenied
            || statusCode == StatusCodes.BadIdentityTokenInvalid
            || statusCode == StatusCodes.BadIdentityTokenRejected
            || statusCode == StatusCodes.BadUserSignatureInvalid;

    /// <summary>
    /// Reports whether a failed condition refresh means that the server does not support it.
    /// </summary>
    /// <param name="statusCode">Status code of the failed ConditionRefresh call.</param>
    /// <returns><c>true</c> for BadNotSupported, BadNotImplemented, BadMethodInvalid, or BadNodeIdUnknown.</returns>
    // SDS-CMP-132 — Status codes of an unsupported condition refresh
    internal static bool IsConditionRefreshNotSupported(StatusCode statusCode)
        => statusCode == StatusCodes.BadNotSupported
            || statusCode == StatusCodes.BadNotImplemented
            || statusCode == StatusCodes.BadMethodInvalid
            || statusCode == StatusCodes.BadNodeIdUnknown;

    /// <summary>
    /// Reports whether an exception means that the session or its connection to the server is lost or cancelled.
    /// </summary>
    /// <param name="exception">Exception thrown by a service call.</param>
    /// <returns><c>true</c> for a cancellation, a disposed session, or a communication, session, or secure channel status code.</returns>
    // SDS-CMP-117 — Failures that keep failing the attempt
    internal static bool IsConnectionLost(Exception exception) => exception switch
    {
        OperationCanceledException or ObjectDisposedException => true,
        ServiceResultException serviceResult => IsConnectionLost(serviceResult.StatusCode),
        _ => false
    };

    private static bool IsConnectionLost(StatusCode statusCode)
        => statusCode == StatusCodes.BadCommunicationError
            || statusCode == StatusCodes.BadConnectionClosed
            || statusCode == StatusCodes.BadDisconnect
            || statusCode == StatusCodes.BadNotConnected
            || statusCode == StatusCodes.BadServerNotConnected
            || statusCode == StatusCodes.BadSecureChannelClosed
            || statusCode == StatusCodes.BadSecureChannelIdInvalid
            || statusCode == StatusCodes.BadSessionClosed
            || statusCode == StatusCodes.BadSessionIdInvalid
            || statusCode == StatusCodes.BadSessionNotActivated
            || statusCode == StatusCodes.BadTimeout
            || statusCode == StatusCodes.BadRequestTimeout;

    /// <summary>
    /// Maps the OPC UA session connection state to the device state.
    /// </summary>
    // SDS-OPC-126 — Reconnecting, Failover, and Disconnected to Connecting
    public static DeviceState ToDeviceState(ConnectionState state) => state switch
    {
        ConnectionState.Connecting => DeviceState.Connecting,
        ConnectionState.Connected => DeviceState.Connected,
        ConnectionState.Reconnecting or ConnectionState.Failover or ConnectionState.Disconnected => DeviceState.Connecting,
        _ => DeviceState.Stopped
    };
}
