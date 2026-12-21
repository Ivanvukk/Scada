using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section C of the OPC UA integration test plan: authentication.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class AuthenticationTests(RigFixture rig, ITestOutputHelper output)
{
    [Fact]
    [Trait("TestCase", "IT-OPC-20")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-09.1")]
    public async Task Authentication_None_opens_an_anonymous_session()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It20" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await WaitForStateAsync(consumer, DeviceState.Connected);
        // The server's own record of the session: anonymous, with no user identity.
        var session = await WaitForSessionAsync(client, device);
        var security = Assert.Single(await client.SessionSecurityDiagnosticsAsync(), s => s.SessionId == session.SessionId);
        Assert.Equal("Anonymous", security.AuthenticationMechanism);
        // The SDK server names the anonymous identity "Anonymous". No configured user name is used.
        Assert.Contains(security.ClientUserIdOfSession ?? string.Empty, new[] { string.Empty, "Anonymous" });
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-20")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-09.1")]
    public async Task Authentication_None_sends_no_user_token_so_a_server_without_anonymous_login_refuses_it()
    {
        // With anonymous login off on the server, the same settings must fail: that proves no user token is sent.
        var server = await rig.NoAnonymousOpcPlcAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = server.ServiceEndpointUrl, DeviceName = "It20NoAnonymous" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, server);

        await WaitForStateAsync(consumer, DeviceState.Faulted);
        Assert.DoesNotContain(service.StateChanges(), c => c.New == DeviceState.Connected);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-21")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-09.2")]
    [Trait("Requirement", "FDS-OPC-04.1")]
    [Trait("Requirement", "FDS-OPC-04.3")]
    public async Task User_name_login_reads_the_credential_from_the_secret_store_and_never_logs_the_password()
    {
        var server = await rig.NoAnonymousOpcPlcAsync();
        var (device, secrets) = UserNameDevice(server.ServiceEndpointUrl, "It21", rig.OpcPlcUserPassword);
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, server, secrets);

        await WaitForStateAsync(consumer, DeviceState.Connected);
        Assert.False(LogContains(service, rig.OpcPlcUserPassword), "The password appears in the captured log");
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-23")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-09.4")]
    [Trait("Requirement", "FDS-OPC-09.5")]
    [Trait("Requirement", "FDS-OPC-20.9")]
    [Trait("Requirement", "FDS-OPC-20.10")]
    public async Task Rejected_user_identity_is_Faulted_and_logs_the_server_status_code()
    {
        var (device, secrets) = UserNameDevice(rig.ServiceEndpointUrl, "It23", TestSecrets.NewPassword());
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, secrets: secrets);

        await WaitForStateAsync(consumer, DeviceState.Faulted);
        // FDS-OPC-20.9: the failed attempt is logged with the device, the server status code, and the message the server returned.
        var failure = service.Logs.Entries.First(e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error && e.Properties.ContainsKey("ErrorMessage"));
        output.WriteLine($"Failed attempt entry: {failure.Message}");
        Assert.Equal("It23", failure.Properties["DeviceName"]);
        var statusCode = failure.Properties["StatusCode"]?.ToString() ?? string.Empty;
        Assert.True(statusCode.Contains("BadUserAccessDenied", StringComparison.Ordinal)
            || statusCode.Contains("BadIdentityTokenRejected", StringComparison.Ordinal), $"the entry carries the server status code, got '{statusCode}'");
        // OPC PLC returns no text with BadUserAccessDenied, so the entry carries the server's (empty) message as it came.
        Assert.True(failure.Properties.ContainsKey("ErrorMessage"), "the entry carries the server's message");
    }

    /// <summary>How the PKCS#12 file of a certificate credential is broken.</summary>
    public enum BrokenPfx
    {
        /// <summary>No file at the path.</summary>
        Missing,

        /// <summary>The file is not a PKCS#12 file.</summary>
        Corrupt,

        /// <summary>A valid file with another password.</summary>
        WrongPassword
    }

    [Theory]
    [InlineData(BrokenPfx.Missing)]
    [InlineData(BrokenPfx.Corrupt)]
    [InlineData(BrokenPfx.WrongPassword)]
    [Trait("TestCase", "IT-OPC-24")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-09.6")]
    [Trait("Requirement", "FDS-OPC-09.7")]
    [Trait("Requirement", "FDS-OPC-04.3")]
    public async Task Unreadable_PKCS12_file_or_wrong_password_is_Faulted_without_a_session(BrokenPfx broken)
    {
        await using var client = await rig.ConnectTestClientAsync();
        using var files = new TempDirectory();
        var path = Path.Combine(files.Path, "user.pfx");
        var password = TestSecrets.NewPassword();
        switch (broken)
        {
            case BrokenPfx.Corrupt:
                await File.WriteAllBytesAsync(path, RandomNumberGenerator.GetBytes(512));
                break;
            case BrokenPfx.WrongPassword:
                await File.WriteAllBytesAsync(path, UserCertificate(TestSecrets.NewPassword()));
                break;
        }

        var credentialId = Guid.NewGuid();
        var secrets = new TestSecretStore();
        secrets.SetItem(credentialId, "CertificatePath", path);
        secrets.SetItem(credentialId, "CertificatePassword", password);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = $"It24{broken}",
            Authentication = DeviceAuthentication.Certificate,
            CredentialId = credentialId
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, secrets: secrets);

        await WaitForStateAsync(consumer, DeviceState.Faulted);
        Assert.False(await HasSessionAsync(client, device, CancellationToken.None), "No session is opened");
        Assert.False(LogContains(service, password), "The certificate password appears in the captured log");
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-25")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-04.5")]
    [Trait("Requirement", "FDS-OPC-04.6")]
    [Trait("Requirement", "FDS-OPC-04.7")]
    [Trait("Requirement", "FDS-OPC-04.8")]
    [Trait("Requirement", "FDS-OPC-17.10")]
    [Trait("Requirement", "FDS-OPC-17.12")]
    public async Task Missing_password_is_Misconfigured_without_a_session_and_is_read_again_after_one_reconnect_period()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var credentialId = Guid.NewGuid();
        var secrets = new TestSecretStore();
        secrets.SetItem(credentialId, "UserName", rig.OpcPlcUser);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = "It25",
            Authentication = DeviceAuthentication.UserName,
            CredentialId = credentialId
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, secrets: secrets);

        await WaitForStateAsync(consumer, DeviceState.Misconfigured);
        Assert.Contains(service.Logs.Entries, e => e.Level == LogLevel.Error
            && e.Exception?.Message.Contains("It25", StringComparison.Ordinal) == true
            && e.Exception.Message.Contains("Password", StringComparison.Ordinal));
        // Step 2 of the case: the password is added after 2 s. Until then, no session.
        await Eventually.NeverAsync(ct => HasSessionAsync(client, device, ct), TimeSpan.FromSeconds(2), () => "a session exists while Misconfigured");
        Assert.DoesNotContain(service.StateChanges(), c => c.New is DeviceState.Connecting or DeviceState.Connected);

        var addedAt = DateTimeOffset.UtcNow;
        secrets.SetItem(credentialId, "Password", rig.OpcPlcUserPassword);
        // The credential is read again within 1 reconnect period (+ 1250 ms), and the attempt it starts then needs its connect time.
        // Still rules out a credential that is never read again or read only after the default reconnect period of 5000 ms.
        var readAgain = ReconnectPeriod + TimeSpan.FromMilliseconds(1250);
        var deadline = readAgain + ConnectTimeAllowance;
        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Connected), deadline,
            "Connected within 1 reconnect period + 1250 ms + the connect time after the password is added");
        var connected = service.StateChanges().First(c => c.New == DeviceState.Connected);
        var attemptStart = service.ConnectionEvents().Last(e => e.Outcome == "AttemptStarted" && e.At <= connected.At).At;
        output.WriteLine($"Connected {(connected.At - addedAt).TotalMilliseconds:F0} ms after the password was added, connect time {(connected.At - attemptStart).TotalMilliseconds:F0} ms");
        Assert.InRange((attemptStart - addedAt).TotalMilliseconds, 0, readAgain.TotalMilliseconds);
        Assert.InRange((connected.At - addedAt).TotalMilliseconds, 0, deadline.TotalMilliseconds);
    }

    /// <summary>
    /// Time from the attempt start to Connected for a UserName session with SignAndEncrypt. Measured on the rig in 7 runs at
    /// 1128 to 1751 ms (median about 1230 ms), of which about 780 ms is the structure type loading (SDS-OPC-321).
    /// 7500 ms is about 4 times the slowest run, for a loaded host during the full suite. The timing of the read is proven by
    /// the attempt start, so this allowance only rules out an attempt that never connects.
    /// </summary>
    private static readonly TimeSpan ConnectTimeAllowance = TimeSpan.FromMilliseconds(7500);

    [Fact]
    [Trait("TestCase", "IT-OPC-26")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-25.1")]
    [Trait("Requirement", "FDS-OPC-25.2")]
    [Trait("Requirement", "FDS-OPC-25.3")]
    [Trait("Requirement", "FDS-OPC-24.2")]
    public async Task User_name_over_security_mode_None_connects_and_warns_on_each_attempt()
    {
        var (device, secrets) = UserNameDevice(rig.ServiceEndpointUrl, "It26", rig.OpcPlcUserPassword);
        device = device with { SecurityMode = OpcUaSecurityMode.None };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, secrets: secrets);

        await WaitForStateAsync(consumer, DeviceState.Connected);
        var attempts = service.ConnectionEvents().Count(e => e.Outcome == "AttemptStarted");
        var unencrypted = service.Logs.Entries.Count(e => e.Level == LogLevel.Warning
            && e.Message.Contains("It26", StringComparison.Ordinal) && e.Message.Contains("unencrypted", StringComparison.Ordinal)
            && e.Message.Contains("user name and password", StringComparison.Ordinal));
        var securityNone = service.Logs.Entries.Count(e => e.Level == LogLevel.Warning
            && e.Message.Contains("It26", StringComparison.Ordinal) && e.Message.Contains("security mode None", StringComparison.Ordinal)
            && !e.Message.Contains("unencrypted", StringComparison.Ordinal));
        Assert.True(attempts >= 1);
        Assert.True(unencrypted >= attempts, $"{unencrypted} unencrypted-credential warnings for {attempts} attempts");
        Assert.True(securityNone >= attempts, $"{securityNone} security-mode-None warnings for {attempts} attempts");
    }

    /// <summary>A UserName device with OPC PLC's default user and <paramref name="password"/> in the secret store.</summary>
    private (TestDeviceConfiguration Device, TestSecretStore Secrets) UserNameDevice(string endpointUrl, string name, string password)
    {
        var credentialId = Guid.NewGuid();
        var secrets = new TestSecretStore();
        secrets.SetItem(credentialId, "UserName", rig.OpcPlcUser);
        secrets.SetItem(credentialId, "Password", password);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = endpointUrl,
            DeviceName = name,
            Authentication = DeviceAuthentication.UserName,
            CredentialId = credentialId
        };
        return (device, secrets);
    }

    /// <summary>A valid PKCS#12 file of a self-signed user certificate, protected by <paramref name="password"/>.</summary>
    private static byte[] UserCertificate(string password)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=scada-it-user", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        return certificate.Export(X509ContentType.Pkcs12, password);
    }
}
