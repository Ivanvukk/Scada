using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section B of the OPC UA integration test plan: application certificate and server trust.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class CertificateTrustTests(RigFixture rig, ITestOutputHelper output)
{
    private const string ApplicationName = "Scada.OpcUaDeviceService";

    [Fact]
    [Trait("TestCase", "IT-OPC-10")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-07.1")]
    [Trait("Requirement", "FDS-OPC-07.2")]
    [Trait("Requirement", "FDS-OPC-07.3")]
    [Trait("Requirement", "FDS-OPC-07.4")]
    public async Task First_start_creates_a_self_signed_RSA_2048_application_certificate_with_the_service_identity()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It10" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);

        var file = Assert.Single(Directory.GetFiles(Path.Combine(service.PkiRoot, "own", "certs"), "*.der"));
        using var certificate = X509CertificateLoader.LoadCertificateFromFile(file);
        var hostName = Opc.Ua.Utils.GetHostName();
        Assert.Equal(certificate.SubjectName.RawData, certificate.IssuerName.RawData);
        using var key = certificate.GetRSAPublicKey();
        Assert.NotNull(key);
        Assert.Equal(2048, key.KeySize);
        Assert.Equal(ApplicationName, certificate.GetNameInfo(X509NameType.SimpleName, false));
        Assert.Contains($"DC={hostName}", certificate.Subject, StringComparison.OrdinalIgnoreCase);
        // The application URI is a URI entry of the subject alternative name.
        var names = certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().Single().Format(false);
        Assert.Contains($"urn:{hostName}:{ApplicationName}", names, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-11")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-08.6")]
    public async Task Restart_with_the_same_PKI_folder_keeps_the_certificate_and_the_trust_lists()
    {
        using var root = new TempDirectory();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It11" };
        var start = new ServiceStartOptions { ContentRoot = root };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        string thumbprint;
        string[] trustLists;
        await using (var first = await ServiceUnderTest.StartAsync(rig, device, output, options: start))
        {
            await WaitForStateAsync(consumer, DeviceState.Connected);
            thumbprint = OwnThumbprint(first.PkiRoot);
            trustLists = TrustListFiles(first.PkiRoot);
        }

        var skip = consumer.States.Count;
        await using var second = await ServiceUnderTest.StartAsync(rig, device, output, options: start);
        await WaitForStateAsync(consumer, DeviceState.Connected, skip: skip);

        Assert.Equal(thumbprint, OwnThumbprint(second.PkiRoot));
        Assert.Equal(trustLists, TrustListFiles(second.PkiRoot));
    }

    private static string OwnThumbprint(string pkiRoot)
    {
        var file = Assert.Single(Directory.GetFiles(Path.Combine(pkiRoot, "own", "certs"), "*.der"));
        using var certificate = X509CertificateLoader.LoadCertificateFromFile(file);
        return certificate.Thumbprint;
    }

    /// <summary>Every file of the trusted, issuer, and rejected lists, with a hash of its content.</summary>
    private static string[] TrustListFiles(string pkiRoot) =>
        new[] { "trusted", "issuer", "rejected" }
            .Select(list => Path.Combine(pkiRoot, list))
            .Where(Directory.Exists)
            .SelectMany(list => Directory.GetFiles(list, "*", SearchOption.AllDirectories))
            .Select(file => $"{Path.GetRelativePath(pkiRoot, file)}:{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}")
            .Order(StringComparer.Ordinal)
            .ToArray();

    [Fact]
    [Trait("TestCase", "IT-OPC-12")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-08.1")]
    [Trait("Requirement", "FDS-OPC-08.3")]
    [Trait("Requirement", "FDS-OPC-17.25")]
    public async Task Untrusted_server_with_auto_accept_off_is_refused_and_its_certificate_goes_to_the_rejected_list()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It12" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, options: new ServiceStartOptions { TrustServer = false });

        await Eventually.HoldsAsync(() => RejectedCertificates(service).Any(c => c.SequenceEqual(rig.OpcPlc.Certificate)), Eventually.DefaultDeadline,
            "OPC PLC's certificate is in the rejected list");
        await ExpectRefusedAsync(service, client, device);
    }

    private static List<byte[]> RejectedCertificates(ServiceUnderTest service)
    {
        var rejected = Path.Combine(service.PkiRoot, "rejected");
        return Directory.Exists(rejected)
            ? Directory.GetFiles(rejected, "*.der", SearchOption.AllDirectories).Select(File.ReadAllBytes).ToList()
            : [];
    }

    /// <summary>
    /// No session for 3 reconnect periods, attempts keep failing, and the device stays Connecting (FDS-OPC-17.25: Faulted is only
    /// for a rejected identity or an unreadable PKCS#12 file).
    /// </summary>
    private static async Task ExpectRefusedAsync(ServiceUnderTest service, OpcUaTestClient? client, TestDeviceConfiguration device)
    {
        await Eventually.HoldsAsync(() => service.ConnectionEvents().Count(e => e.Outcome.StartsWith("Failed", StringComparison.Ordinal)) >= 2,
            Eventually.DefaultDeadline, "two connection attempts fail");
        await Eventually.NeverAsync(async ct => service.StateChanges().Any(c => c.New is DeviceState.Connected or DeviceState.Faulted)
                || (client is not null && await HasSessionAsync(client, device, ct)),
            ReconnectPeriod * 3, () => $"no session and no Connected or Faulted; states [{string.Join(", ", service.StateChanges().Select(c => c.New))}]");
        Assert.Equal(DeviceState.Connecting, service.StateChanges()[^1].New);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-13")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-08.2")]
    [Trait("Requirement", "FDS-OPC-24.1")]
    public async Task Untrusted_server_with_auto_accept_on_is_accepted_with_a_warning_at_each_attempt()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It13", AutoAcceptUntrustedCertificates = true };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, options: new ServiceStartOptions { TrustServer = false });
        await WaitForStateAsync(consumer, DeviceState.Connected);

        // A second attempt: drop the connection, and wait for the next Connected.
        var lostAt = DateTimeOffset.UtcNow;
        await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
        try
        {
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostAt && c.New == DeviceState.Connecting),
                Eventually.DefaultDeadline, "the connection is lost");
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
        }

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostAt && c.New == DeviceState.Connected),
            Eventually.DefaultDeadline, "Connected again");
        // Every attempt start has its own warning, logged right with it: within 250 ms. Still rules out one warning for all attempts.
        var entries = service.Logs.Entries;
        var attempts = entries.Select((e, i) => (e, i))
            .Where(x => x.e.Properties.TryGetValue("Outcome", out var outcome) && Equals(outcome, "AttemptStarted")).ToList();
        Assert.True(attempts.Count >= 2, $"Two attempts or more; got {attempts.Count}");
        Assert.All(attempts, attempt => Assert.Contains(entries.Skip(attempt.i).Take(5), e => e.Level == LogLevel.Warning
            && e.Message.Contains("It13", StringComparison.Ordinal) && e.Message.Contains("auto-accept", StringComparison.Ordinal)
            && e.Timestamp - attempt.e.Timestamp < TimeSpan.FromMilliseconds(250)));
    }

    /// <summary>How the server certificate of IT-OPC-14 is wrong.</summary>
    public enum WrongCertificate
    {
        /// <summary>The certificate does not hold the host the service dials.</summary>
        WrongHostName,

        /// <summary>The validity period ended.</summary>
        Expired,

        /// <summary>The validity period has not started.</summary>
        NotYetValid
    }

    // The revoked variant (FDS-OPC-08.8) is Deferred: OPC PLC 2.15.16 does not start with a CA-signed certificate from --af and --pk
    // (BadCertificateChainIncomplete on its own certificate, with the CA given by --if or in its issuer store), so it cannot present one.
    [Theory]
    [InlineData(WrongCertificate.WrongHostName)]
    [InlineData(WrongCertificate.Expired)]
    [InlineData(WrongCertificate.NotYetValid)]
    [Trait("TestCase", "IT-OPC-14")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-08.5")]
    [Trait("Requirement", "FDS-OPC-08.7")]
    [Trait("Requirement", "FDS-OPC-17.25")]
    public async Task Wrong_server_certificate_is_refused_even_with_auto_accept_on(WrongCertificate wrong)
    {
        var now = DateTimeOffset.UtcNow;
        await using var server = await rig.StartOwnOpcPlcAsync(alias => wrong switch
        {
            WrongCertificate.WrongHostName => ServerCertificate.Create(alias, [RigFixture.ToxiproxyAlias], includeLoopback: false, now.AddDays(-1), now.AddDays(30)),
            WrongCertificate.Expired => ServerCertificate.Create(alias, [RigFixture.ToxiproxyAlias], includeLoopback: true, now.AddDays(-30), now.AddDays(-1)),
            _ => ServerCertificate.Create(alias, [RigFixture.ToxiproxyAlias], includeLoopback: true, now.AddDays(10), now.AddDays(40))
        });
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = server.ServiceEndpointUrl,
            DeviceName = $"It14{wrong}",
            AutoAcceptUntrustedCertificates = true
        };

        // The test client refuses a certificate outside its validity period too, so those variants check the service side only.
        await using var client = wrong == WrongCertificate.WrongHostName ? await server.ConnectTestClientAsync() : null;
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, server);

        await ExpectRefusedAsync(service, client, device);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-15")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-08.4")]
    public async Task Trusted_valid_server_certificate_matching_the_host_is_accepted()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It15" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForSessionAsync(client, device);
        Assert.Empty(RejectedCertificates(service));
    }
}
