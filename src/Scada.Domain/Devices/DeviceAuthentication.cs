namespace Scada.Domain.Devices;

/// <summary>
/// Defines how a device service authenticates to a device.
/// Not every protocol supports every option (e.g., Modbus supports only None).
/// </summary>
public enum DeviceAuthentication
{
    /// <summary>
    /// No authentication (anonymous).
    /// </summary>
    None,

    /// <summary>
    /// User name and password.
    /// </summary>
    UserName,

    /// <summary>
    /// X.509 client certificate with private key.
    /// </summary>
    Certificate
}
