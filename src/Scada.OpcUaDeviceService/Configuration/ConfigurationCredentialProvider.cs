using Scada.Domain.Devices;

namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// Reads credentials from configuration section "Credentials:{id}".
/// Keep secrets out of appsettings.json: use user secrets in development
/// (<c>dotnet user-secrets set "Credentials:{id}:Password" "..."</c>) and
/// environment variables (<c>Credentials__{id}__Password</c>) in containers.
/// </summary>
// SDS-OPC-22 — Secret store adapter over section Credentials:{CredentialId}
public sealed class ConfigurationCredentialProvider(IConfiguration configuration) : ICredentialProvider
{
    /// <inheritdoc />
    public Task<DeviceCredential?> GetCredentialAsync(Guid credentialId, CancellationToken cancellationToken)
    {
        var credential = configuration.GetSection($"Credentials:{credentialId}").Get<DeviceCredential>();
        return Task.FromResult(credential);
    }
}
