using Scada.Domain.Devices;

namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// Resolves device credentials (secrets) by id.
/// </summary>
public interface ICredentialProvider
{
    /// <summary>
    /// Gets the credential with the given id.
    /// </summary>
    /// <param name="credentialId">Id from <see cref="Device.CredentialId"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The credential, or <c>null</c> if it does not exist.</returns>
    Task<DeviceCredential?> GetCredentialAsync(Guid credentialId, CancellationToken cancellationToken);
}
