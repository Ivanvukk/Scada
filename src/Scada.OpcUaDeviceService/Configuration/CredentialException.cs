namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// The credential that the device's authentication mode requires is missing or incomplete.
/// The message names the device and the missing credential item, never a secret.
/// </summary>
// SDS-OPC-27 — Missing or incomplete credential
public sealed class CredentialException : Exception
{
    /// <summary>
    /// Creates the exception for one missing credential item.
    /// </summary>
    /// <param name="deviceName">Name of the device.</param>
    /// <param name="missingItem">Missing credential item, for example <c>Password</c>.</param>
    // SDS-OPC-24 — Message takes no secret value
    public CredentialException(string deviceName, string missingItem)
        : base($"Credential of device '{deviceName}' is missing {missingItem}.")
    {
        DeviceName = deviceName;
        MissingItem = missingItem;
    }

    /// <summary>
    /// Name of the device.
    /// </summary>
    public string DeviceName { get; }

    /// <summary>
    /// Missing credential item: CredentialId, Credential, UserName, Password, or CertificatePath.
    /// </summary>
    public string MissingItem { get; }
}
