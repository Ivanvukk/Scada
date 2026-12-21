using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Security;

public sealed class PfxCertificateProviderTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-04.4")]
    [Trait("Requirement", "SDS-OPC-25")]
    public async Task User_certificate_is_served_from_memory_and_writes_no_file()
    {
        using var directory = new TempDirectory();
        directory.WritePfx("user.pfx", "pfx-pw");
        var before = directory.Files();

        var provider = new PfxCertificateProvider(Path.Combine(directory.Path, "user.pfx"), "pfx-pw");
        using var certificate = await provider.GetPrivateKeyCertificateAsync(provider.Identifier, null, null, CancellationToken.None);

        Assert.NotNull(certificate);
        Assert.True(certificate.HasPrivateKey);
        Assert.Equal(before, directory.Files());
    }
}
