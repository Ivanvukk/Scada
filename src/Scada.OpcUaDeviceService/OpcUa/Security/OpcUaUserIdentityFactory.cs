using System.Text;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Configuration;

namespace Scada.OpcUaDeviceService.OpcUa.Security;

/// <summary>
/// Creates the OPC UA user identity from the device's generic authentication settings.
/// </summary>
public sealed class OpcUaUserIdentityFactory(ICredentialProvider credentialProvider)
{
    /// <summary>
    /// Creates the user identity for a device.
    /// </summary>
    /// <param name="device">Device whose authentication is used.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The identity, or <c>null</c> for anonymous access.</returns>
    /// <exception cref="CredentialException">The required credential is missing or incomplete.</exception>
    // SDS-OPC-26 — Credential held only as a local, never serialized
    public async Task<IUserIdentity?> CreateAsync(Device device, CancellationToken cancellationToken)
    {
        var credential = await GetCheckedCredentialAsync(device, cancellationToken);
        if (credential is null)
        {
            return null;
        }

        switch (device.Authentication)
        {
            // SDS-OPC-60 — User name and UTF-8 password bytes
            case DeviceAuthentication.UserName:
                return new UserIdentity(credential.UserName!, Encoding.UTF8.GetBytes(credential.Password!));

            // SDS-OPC-61 — Certificate identity from the PKCS#12 file
            case DeviceAuthentication.Certificate:
                var provider = new PfxCertificateProvider(credential.CertificatePath!, credential.CertificatePassword);
                var passwordProvider = new CertificatePasswordProvider((credential.CertificatePassword ?? string.Empty).AsSpan());
                return await UserIdentity.CreateAsync(provider.Identifier, passwordProvider, provider, cancellationToken);

            default:
                throw new NotSupportedException($"Authentication '{device.Authentication}' is not supported for OPC UA.");
        }
    }

    /// <summary>
    /// Reads the device's credential and checks that every item its authentication mode requires is present.
    /// </summary>
    /// <param name="device">Device whose credential is checked.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="CredentialException">The required credential is missing or incomplete.</exception>
    // SDS-OPC-205 — Credential pre-check before connecting
    public Task CheckCredentialAsync(Device device, CancellationToken cancellationToken)
        => GetCheckedCredentialAsync(device, cancellationToken);

    // SDS-OPC-21 — Fetch the credential only for UserName or Certificate
    private async Task<DeviceCredential?> GetCheckedCredentialAsync(Device device, CancellationToken cancellationToken)
    {
        if (device.Authentication is not (DeviceAuthentication.UserName or DeviceAuthentication.Certificate))
        {
            return null;
        }

        // SDS-OPC-27 — Name the device and the missing credential item
        if (device.CredentialId is not { } credentialId)
        {
            throw new CredentialException(device.Name, nameof(Device.CredentialId));
        }

        var credential = await credentialProvider.GetCredentialAsync(credentialId, cancellationToken)
            ?? throw new CredentialException(device.Name, "Credential");

        if (device.Authentication == DeviceAuthentication.UserName)
        {
            if (string.IsNullOrEmpty(credential.UserName))
            {
                throw new CredentialException(device.Name, nameof(DeviceCredential.UserName));
            }

            // SDS-OPC-28 — Null or empty password is a missing item
            if (string.IsNullOrEmpty(credential.Password))
            {
                throw new CredentialException(device.Name, nameof(DeviceCredential.Password));
            }
        }
        else if (string.IsNullOrEmpty(credential.CertificatePath))
        {
            throw new CredentialException(device.Name, nameof(DeviceCredential.CertificatePath));
        }

        return credential;
    }
}
