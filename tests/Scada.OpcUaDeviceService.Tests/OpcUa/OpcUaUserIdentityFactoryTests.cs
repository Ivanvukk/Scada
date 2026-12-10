using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class OpcUaUserIdentityFactoryTests
{
    private static Device UserNameDevice(Guid? credentialId)
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Authentication = DeviceAuthentication.UserName;
        device.CredentialId = credentialId;
        return device;
    }

    public static TheoryData<Guid?, DeviceCredential?, string> MissingItems() => new()
    {
        { null, null, "CredentialId" },
        { Guid.NewGuid(), null, "Credential" },
        { Guid.NewGuid(), new DeviceCredential { Password = "x" }, "UserName" },
        { Guid.NewGuid(), new DeviceCredential { UserName = "operator", Password = "" }, "Password" }
    };

    [Theory]
    [MemberData(nameof(MissingItems))]
    [Trait("Requirement", "FDS-OPC-04.5")]
    [Trait("Requirement", "FDS-OPC-17.10")]
    [Trait("Requirement", "SDS-OPC-27")]
    [Trait("Requirement", "SDS-OPC-28")]
    [Trait("Requirement", "SDS-OPC-205")]
    public async Task Credential_check_names_the_device_and_the_missing_item(Guid? credentialId, DeviceCredential? credential, string item)
    {
        var factory = new OpcUaUserIdentityFactory(new FakeCredentialProvider(credential));

        var ex = await Assert.ThrowsAsync<CredentialException>(() => factory.CheckCredentialAsync(UserNameDevice(credentialId), CancellationToken.None));

        Assert.Equal("PLC_1", ex.DeviceName);
        Assert.Equal(item, ex.MissingItem);
        Assert.Contains("PLC_1", ex.Message);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.5")]
    [Trait("Requirement", "SDS-OPC-205")]
    public async Task Credential_check_passes_for_a_complete_credential_and_for_anonymous_access()
    {
        var factory = new OpcUaUserIdentityFactory(new FakeCredentialProvider(new DeviceCredential { UserName = "operator", Password = "pw" }));

        await factory.CheckCredentialAsync(UserNameDevice(Guid.NewGuid()), CancellationToken.None);
        await factory.CheckCredentialAsync(FakeDeviceConfigurationProvider.ValidDevice(), CancellationToken.None);
    }
}
