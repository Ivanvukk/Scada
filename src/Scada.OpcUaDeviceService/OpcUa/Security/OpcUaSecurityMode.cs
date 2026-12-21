namespace Scada.OpcUaDeviceService.OpcUa.Security;

/// <summary>
/// Defines the OPC UA message security mode.
/// </summary>
public enum OpcUaSecurityMode
{
    /// <summary>
    /// No security.
    /// </summary>
    None,

    /// <summary>
    /// Messages are signed.
    /// </summary>
    Sign,

    /// <summary>
    /// Messages are signed and encrypted.
    /// </summary>
    SignAndEncrypt
}
