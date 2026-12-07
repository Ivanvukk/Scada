using System.Text;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Configuration;

namespace Scada.OpcUaDeviceService.OpcUa;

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
    public async Task<IUserIdentity?> CreateAsync(Device device, CancellationToken cancellationToken)
    {
        if (device.Authentication == DeviceAuthentication.None)
        {
            return null;
        }

        var credential = await GetCredentialAsync(device, cancellationToken);

        switch (device.Authentication)
        {
            case DeviceAuthentication.UserName:
                if (string.IsNullOrEmpty(credential.UserName))
                {
                    throw new InvalidOperationException($"Credential for device '{device.Name}' has no UserName.");
                }

                return new UserIdentity(credential.UserName, Encoding.UTF8.GetBytes(credential.Password ?? string.Empty));

            case DeviceAuthentication.Certificate:
                if (string.IsNullOrEmpty(credential.CertificatePath))
                {
                    throw new InvalidOperationException($"Credential for device '{device.Name}' has no CertificatePath.");
                }

                var provider = new PfxCertificateProvider(credential.CertificatePath, credential.CertificatePassword);
                var passwordProvider = new CertificatePasswordProvider((credential.CertificatePassword ?? string.Empty).AsSpan());
                return await UserIdentity.CreateAsync(provider.Identifier, passwordProvider, provider, cancellationToken);

            default:
                throw new NotSupportedException($"Authentication '{device.Authentication}' is not supported for OPC UA.");
        }
    }

    private async Task<DeviceCredential> GetCredentialAsync(Device device, CancellationToken cancellationToken)
    {
        if (device.CredentialId is not { } credentialId)
        {
            throw new InvalidOperationException(
                $"Device '{device.Name}' uses {device.Authentication} authentication but has no CredentialId.");
        }

        return await credentialProvider.GetCredentialAsync(credentialId, cancellationToken)
            ?? throw new InvalidOperationException($"Credential {credentialId} for device '{device.Name}' was not found.");
    }
}
