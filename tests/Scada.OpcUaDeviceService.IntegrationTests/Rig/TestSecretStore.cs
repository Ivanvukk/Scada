using Microsoft.Extensions.Configuration;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// In-memory secret store of one test: the <c>Credentials:{CredentialId}</c> section the service reads its credential from.
/// It is never written to disk, so a file that holds a password can only come from the service (IT-SVC-05).
/// A test may add or change a credential while the service runs.
/// </summary>
internal sealed class TestSecretStore : ConfigurationProvider, IConfigurationSource
{
    /// <summary>Puts one item of a credential, for example <c>Password</c>, into the store.</summary>
    public void SetItem(Guid credentialId, string item, string value)
    {
        Set($"Credentials:{credentialId}:{item}", value);
        OnReload();
    }

    /// <inheritdoc />
    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;
}
