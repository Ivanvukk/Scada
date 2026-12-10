using Microsoft.Extensions.Configuration;
using Scada.OpcUaDeviceService.Configuration;

namespace Scada.OpcUaDeviceService.Tests.Configuration;

public sealed class ConfigurationCredentialProviderTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-04.1")]
    [Trait("Requirement", "SDS-OPC-22")]
    public async Task Credential_is_read_from_section_Credentials_by_its_id()
    {
        var id = Guid.NewGuid();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"Credentials:{id}:UserName"] = "operator",
                [$"Credentials:{id}:Password"] = "pw",
                [$"Credentials:{Guid.NewGuid()}:UserName"] = "other"
            })
            .Build();

        var credential = await new ConfigurationCredentialProvider(configuration).GetCredentialAsync(id, CancellationToken.None);

        Assert.Equal(("operator", "pw"), (credential!.UserName, credential.Password));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.1")]
    [Trait("Requirement", "SDS-OPC-22")]
    public async Task Unknown_credential_id_returns_null()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([]).Build();

        var credential = await new ConfigurationCredentialProvider(configuration).GetCredentialAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Null(credential);
    }
}
