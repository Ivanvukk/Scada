namespace Scada.Domain.Devices;

/// <summary>
/// Secret used by a device service to authenticate to a device.
/// Referenced from <see cref="Device.CredentialId"/> and resolved at runtime from a
/// secret store; never stored in device settings or sent with device configuration.
/// </summary>
public sealed class DeviceCredential
{
    /// <summary>
    /// User name, for <see cref="DeviceAuthentication.UserName"/>.
    /// </summary>
    public string? UserName { get; set; }

    /// <summary>
    /// Password, for <see cref="DeviceAuthentication.UserName"/>.
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Path to a PKCS#12 (.pfx) file with certificate and private key,
    /// for <see cref="DeviceAuthentication.Certificate"/>.
    /// </summary>
    public string? CertificatePath { get; set; }

    /// <summary>
    /// Password of the .pfx file, if it has one.
    /// </summary>
    public string? CertificatePassword { get; set; }
}
