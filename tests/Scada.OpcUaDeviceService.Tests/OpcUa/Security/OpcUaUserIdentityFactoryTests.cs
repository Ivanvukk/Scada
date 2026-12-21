using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Security;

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
        { Guid.NewGuid(), new DeviceCredential { UserName = "operator", Password = "" }, "Password" },
        { Guid.NewGuid(), new DeviceCredential { UserName = "operator", Password = null }, "Password" }
    };

    [Theory]
    [MemberData(nameof(MissingItems))]
    [Trait("Requirement", "FDS-OPC-04.5")]
    [Trait("Requirement", "FDS-OPC-04.6")]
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

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.8")]
    [Trait("Requirement", "SDS-OPC-24")]
    [Trait("Requirement", "SDS-OPC-27")]
    public async Task Credential_error_never_contains_a_secret()
    {
        var userName = new OpcUaUserIdentityFactory(new FakeCredentialProvider(new DeviceCredential { Password = "pw-secret-1" }));
        var certificateDevice = UserNameDevice(Guid.NewGuid());
        certificateDevice.Authentication = DeviceAuthentication.Certificate;
        var certificate = new OpcUaUserIdentityFactory(new FakeCredentialProvider(new DeviceCredential { CertificatePassword = "pfx-secret-2" }));

        var first = await Assert.ThrowsAsync<CredentialException>(() => userName.CheckCredentialAsync(UserNameDevice(Guid.NewGuid()), CancellationToken.None));
        var second = await Assert.ThrowsAsync<CredentialException>(() => certificate.CheckCredentialAsync(certificateDevice, CancellationToken.None));

        Assert.Equal(("UserName", "CertificatePath"), (first.MissingItem, second.MissingItem));
        Assert.DoesNotContain("pw-secret-1", first.ToString());
        Assert.DoesNotContain("pfx-secret-2", second.ToString());
    }
    private static Device CertificateDevice()
    {
        var device = UserNameDevice(Guid.NewGuid());
        device.Authentication = DeviceAuthentication.Certificate;
        return device;
    }

    /// <summary>Counts credential reads.</summary>
    private sealed class CountingCredentialProvider(DeviceCredential? credential) : ICredentialProvider
    {
        public int Calls;

        public Task<DeviceCredential?> GetCredentialAsync(Guid credentialId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(credential);
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.1")]
    [Trait("Requirement", "FDS-OPC-09.1")]
    [Trait("Requirement", "SDS-OPC-21")]
    [Trait("Requirement", "SDS-OPC-59")]
    public async Task Anonymous_device_reads_no_credential_and_gets_no_identity()
    {
        var provider = new CountingCredentialProvider(new DeviceCredential { UserName = "operator", Password = "pw" });
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.CredentialId = Guid.NewGuid();

        var identity = await new OpcUaUserIdentityFactory(provider).CreateAsync(device, CancellationToken.None);

        Assert.Null(identity);
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.1")]
    [Trait("Requirement", "FDS-OPC-09.2")]
    [Trait("Requirement", "SDS-OPC-21")]
    [Trait("Requirement", "SDS-OPC-60")]
    public async Task User_name_device_authenticates_with_the_credential_user_name_and_utf8_password()
    {
        const string password = "pässwörd€";
        var provider = new CountingCredentialProvider(new DeviceCredential { UserName = "operator", Password = password });

        var identity = await new OpcUaUserIdentityFactory(provider).CreateAsync(UserNameDevice(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(1, provider.Calls);
        Assert.Equal(UserTokenType.UserName, identity!.TokenType);
        Assert.Equal("operator", identity.DisplayName);
        var handler = Assert.IsType<UserNameIdentityTokenHandler>(identity.TokenHandler);
        Assert.Equal("operator", handler.UserName);
        Assert.Equal(Encoding.UTF8.GetBytes(password), handler.DecryptedPassword);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.1")]
    [Trait("Requirement", "FDS-OPC-09.3")]
    [Trait("Requirement", "SDS-OPC-21")]
    [Trait("Requirement", "SDS-OPC-61")]
    public async Task Certificate_device_authenticates_with_the_user_certificate_from_the_pkcs12_file()
    {
        using var directory = new TempDirectory();
        var path = directory.WritePfx("user.pfx", "pfx-pw");
        var provider = new CountingCredentialProvider(new DeviceCredential { CertificatePath = path, CertificatePassword = "pfx-pw" });

        var identity = await new OpcUaUserIdentityFactory(provider).CreateAsync(CertificateDevice(), CancellationToken.None);

        Assert.Equal(1, provider.Calls);
        Assert.Equal(UserTokenType.Certificate, identity!.TokenType);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-09.6")]
    [Trait("Requirement", "SDS-OPC-65")]
    public async Task Missing_pkcs12_file_propagates_file_not_found()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "missing.pfx");
        var factory = new OpcUaUserIdentityFactory(new FakeCredentialProvider(new DeviceCredential { CertificatePath = path, CertificatePassword = "pfx-pw" }));

        var ex = await Assert.ThrowsAsync<FileNotFoundException>(() => factory.CreateAsync(CertificateDevice(), CancellationToken.None));

        Assert.Equal(path, ex.FileName);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.3")]
    [Trait("Requirement", "FDS-OPC-09.7")]
    [Trait("Requirement", "SDS-OPC-24")]
    [Trait("Requirement", "SDS-OPC-65")]
    public async Task Wrong_pkcs12_password_propagates_a_cryptographic_exception_without_the_password()
    {
        using var directory = new TempDirectory();
        var path = directory.WritePfx("user.pfx", "right-secret-3");
        var factory = new OpcUaUserIdentityFactory(new FakeCredentialProvider(new DeviceCredential { CertificatePath = path, CertificatePassword = "wrong-secret-4" }));

        var ex = await Assert.ThrowsAnyAsync<CryptographicException>(() => factory.CreateAsync(CertificateDevice(), CancellationToken.None));

        Assert.DoesNotContain("wrong-secret-4", ex.ToString());
        Assert.DoesNotContain("right-secret-3", ex.ToString());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.4")]
    [Trait("Requirement", "SDS-OPC-26")]
    public void Factory_keeps_no_credential_in_a_field()
    {
        var fields = typeof(OpcUaUserIdentityFactory).GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        Assert.DoesNotContain(fields, f => f.FieldType == typeof(DeviceCredential));
        Assert.All(fields, f => Assert.Equal(typeof(ICredentialProvider), f.FieldType));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.2")]
    [Trait("Requirement", "SDS-OPC-23")]
    public void Opc_ua_settings_have_no_credential_properties()
    {
        var names = typeof(OpcUaSettings).GetProperties().Select(p => p.Name).ToArray();
        var credentialNames = typeof(DeviceCredential).GetProperties().Select(p => p.Name).ToArray();

        Assert.Empty(names.Intersect(credentialNames));
        Assert.DoesNotContain(names, n => n.Contains("Credential", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Password", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-04.2")]
    [Trait("Requirement", "SDS-OPC-23")]
    public void Credential_items_in_the_device_settings_are_ignored()
    {
        var device = FakeDeviceConfigurationProvider.ValidDevice();
        device.Settings = JsonSerializer.Serialize(new { EndpointUrl = "opc.tcp://localhost:4840", UserName = "operator", Password = "pw" });

        var errors = OpcUaDeviceValidator.Validate(device, out var settings);

        Assert.Empty(errors);
        Assert.Equal("opc.tcp://localhost:4840", settings!.EndpointUrl);
    }
}
