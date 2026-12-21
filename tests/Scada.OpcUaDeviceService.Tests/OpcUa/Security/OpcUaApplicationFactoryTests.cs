using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Opc.Ua;
using Opc.Ua.Security.Certificates;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Security;

public sealed class OpcUaApplicationFactoryTests : IAsyncDisposable
{
    private readonly TempDirectory _contentRoot = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddLogging().BuildServiceProvider();
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        _contentRoot.Dispose();
    }

    private string PkiRoot => Path.Combine(_contentRoot.Path, "pki");

    private OpcUaApplicationFactory Factory(string? pkiRoot = null)
        => new(new HostingEnvironment { ContentRootPath = _contentRoot.Path }, Options.Create(new OpcUaOptions { PkiRoot = pkiRoot }),
            new ServiceProviderTelemetryContext(_services), _time);

    private static X509Certificate2 OwnCertificate(string pkiRoot)
        => X509CertificateLoader.LoadCertificateFromFile(Assert.Single(Directory.GetFiles(Path.Combine(pkiRoot, "own", "certs"), "*.der")));

    private static Certificate ServerCertificate(DateTime notBefore, DateTime notAfter)
        => CertificateBuilder.Create("CN=Server, DC=plc01")
            .AddExtension(new X509SubjectAltNameExtension("urn:plc01:Server", ["plc01"]))
            .SetNotBefore(notBefore)
            .SetNotAfter(notAfter)
            .CreateForRSA();

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.1")]
    [Trait("Requirement", "FDS-OPC-07.2")]
    [Trait("Requirement", "FDS-OPC-07.3")]
    [Trait("Requirement", "FDS-OPC-07.4")]
    [Trait("Requirement", "FDS-OPC-07.6")]
    [Trait("Requirement", "SDS-OPC-44")]
    [Trait("Requirement", "SDS-OPC-45")]
    [Trait("Requirement", "SDS-OPC-46")]
    [Trait("Requirement", "SDS-OPC-47")]
    [Trait("Requirement", "SDS-OPC-51")]
    public async Task Missing_certificate_is_created_as_one_2048_bit_rsa_certificate_valid_12_months()
    {
        var configuration = await Factory().CreateAsync(new OpcUaSettings(), CancellationToken.None);

        using var certificate = OwnCertificate(PkiRoot);
        var host = Utils.GetHostName();
        Assert.Equal(2048, certificate.GetRSAPublicKey()!.KeySize);
        Assert.Contains("CN=Scada.OpcUaDeviceService", certificate.Subject);
        Assert.Contains($"DC={host}", certificate.Subject);
        Assert.Equal($"urn:{host}:Scada.OpcUaDeviceService", configuration.ApplicationUri);
        Assert.Contains(configuration.ApplicationUri, X509Utils.GetApplicationUrisFromCertificate(Certificate.From(certificate)));
        Assert.Equal(certificate.NotBefore.AddMonths(12).Date, certificate.NotAfter.Date);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.1")]
    [Trait("Requirement", "FDS-OPC-07.5")]
    [Trait("Requirement", "FDS-OPC-08.6")]
    [Trait("Requirement", "SDS-OPC-44")]
    [Trait("Requirement", "SDS-OPC-48")]
    public async Task Existing_certificate_under_the_configured_pki_root_is_kept_for_the_next_attempt()
    {
        var pkiRoot = Path.Combine(_contentRoot.Path, "volume");
        await Factory(pkiRoot).CreateAsync(new OpcUaSettings(), CancellationToken.None);
        using var first = OwnCertificate(pkiRoot);

        await Factory(pkiRoot).CreateAsync(new OpcUaSettings(), CancellationToken.None);
        using var second = OwnCertificate(pkiRoot);

        Assert.Equal(first.Thumbprint, second.Thumbprint);
        Assert.False(Directory.Exists(PkiRoot));
        Assert.Equal(PkiRoot, Factory().PkiRoot);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.7")]
    [Trait("Requirement", "SDS-OPC-52")]
    public async Task Certificate_less_than_7_days_from_expiry_is_replaced_before_the_attempt()
    {
        await Factory().CreateAsync(new OpcUaSettings(), CancellationToken.None);
        using var old = OwnCertificate(PkiRoot);

        _time.SetUtcNow(old.NotAfter.ToUniversalTime() - TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
        await Factory().CreateAsync(new OpcUaSettings(), CancellationToken.None);

        using var renewed = OwnCertificate(PkiRoot);
        Assert.NotEqual(old.Thumbprint, renewed.Thumbprint);
        Assert.Single(Directory.GetFiles(Path.Combine(PkiRoot, "own", "private")));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.7")]
    [Trait("Requirement", "SDS-OPC-52")]
    public void Only_certificates_less_than_7_days_from_expiry_are_deleted_with_their_key()
    {
        var own = Path.Combine(PkiRoot, "own");
        // Whole seconds, because a certificate stores NotAfter with second precision.
        var start = _time.GetUtcNow();
        var now = start.AddTicks(TimeSpan.TicksPerSecond - (start.Ticks % TimeSpan.TicksPerSecond));
        _time.SetUtcNow(now);
        _contentRoot.WriteStoreCertificate(own, "expired", now.AddDays(-1));
        _contentRoot.WriteStoreCertificate(own, "six-days", now.AddDays(6));
        _contentRoot.WriteStoreCertificate(own, "just-under-seven-days", now.AddDays(7).AddSeconds(-1));
        _contentRoot.WriteStoreCertificate(own, "seven-days", now.AddDays(7));
        _contentRoot.WriteStoreCertificate(own, "eight-days", now.AddDays(8));

        Factory().DeleteExpiringCertificates(PkiRoot);

        Assert.Equal(
        [
            Path.Combine("pki", "own", "certs", "eight-days.der"),
            Path.Combine("pki", "own", "certs", "seven-days.der"),
            Path.Combine("pki", "own", "private", "eight-days.pfx"),
            Path.Combine("pki", "own", "private", "seven-days.pfx")
        ], _contentRoot.Files());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-08.3")]
    [Trait("Requirement", "FDS-OPC-08.4")]
    [Trait("Requirement", "SDS-OPC-54")]
    [Trait("Requirement", "SDS-OPC-57")]
    [Trait("Requirement", "SDS-OPC-58")]
    public async Task Trust_uses_the_pki_stores_with_sdk_auto_accept_off_and_unknown_revocation_rejected()
    {
        var configuration = await Factory().CreateAsync(new OpcUaSettings { AutoAcceptUntrustedCertificates = true }, CancellationToken.None);
        var security = configuration.SecurityConfiguration;

        Assert.Equal(Path.Combine(PkiRoot, "trusted"), security.TrustedPeerCertificates.StorePath);
        Assert.Equal(Path.Combine(PkiRoot, "issuer"), security.TrustedIssuerCertificates.StorePath);
        Assert.Equal(Path.Combine(PkiRoot, "rejected"), security.RejectedCertificateStore!.StorePath);
        Assert.False(security.AutoAcceptUntrustedCertificates);
        Assert.True(security.RejectUnknownRevocationStatus);
        Assert.NotNull(configuration.CertificateManager.AcceptError);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-08.1")]
    [Trait("Requirement", "FDS-OPC-08.3")]
    [Trait("Requirement", "SDS-OPC-54")]
    [Trait("Requirement", "SDS-OPC-55")]
    [Trait("Requirement", "SDS-OPC-57")]
    public async Task Untrusted_server_certificate_is_refused_and_saved_to_the_rejected_store_while_auto_accept_is_off()
    {
        var configuration = await Factory().CreateAsync(new OpcUaSettings(), CancellationToken.None);
        using var server = ServerCertificate(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(30));

        var result = await configuration.CertificateManager.ValidateAsync(server, null, CancellationToken.None);
        await configuration.CertificateManager.FlushRejectedAsync(CancellationToken.None);

        Assert.False(result.IsValid);
        Assert.Single(Directory.GetFiles(Path.Combine(PkiRoot, "rejected"), "*.der", SearchOption.AllDirectories));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-08.2")]
    [Trait("Requirement", "SDS-OPC-55")]
    public async Task Untrusted_server_certificate_is_accepted_while_auto_accept_is_on()
    {
        var configuration = await Factory().CreateAsync(new OpcUaSettings { AutoAcceptUntrustedCertificates = true }, CancellationToken.None);
        using var server = ServerCertificate(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(30));

        var result = await configuration.CertificateManager.ValidateAsync(server, null, CancellationToken.None);

        Assert.True(result.IsValid);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-08.7")]
    [Trait("Requirement", "SDS-OPC-56")]
    public async Task Expired_server_certificate_is_refused_while_auto_accept_is_on()
    {
        var configuration = await Factory().CreateAsync(new OpcUaSettings { AutoAcceptUntrustedCertificates = true }, CancellationToken.None);
        using var server = ServerCertificate(DateTime.UtcNow.AddDays(-30), DateTime.UtcNow.AddDays(-1));

        var result = await configuration.CertificateManager.ValidateAsync(server, null, CancellationToken.None);

        Assert.False(result.IsValid);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-08.4")]
    [Trait("Requirement", "SDS-OPC-58")]
    public async Task Trusted_valid_server_certificate_is_accepted_while_auto_accept_is_off()
    {
        using var server = ServerCertificate(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(30));
        var trusted = Directory.CreateDirectory(Path.Combine(PkiRoot, "trusted", "certs")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(trusted, "server.der"), server.RawData);

        var configuration = await Factory().CreateAsync(new OpcUaSettings(), CancellationToken.None);
        var result = await configuration.CertificateManager.ValidateAsync(server, null, CancellationToken.None);

        Assert.True(result.IsValid);
    }

    public static TheoryData<string, bool, bool> AcceptDecisions() => new()
    {
        { nameof(StatusCodes.BadCertificateUntrusted), true, true },
        { nameof(StatusCodes.BadCertificateUntrusted), false, false },
        { nameof(StatusCodes.BadCertificateHostNameInvalid), true, false },
        { nameof(StatusCodes.BadCertificateTimeInvalid), true, false },
        { nameof(StatusCodes.BadCertificateIssuerTimeInvalid), true, false },
        { nameof(StatusCodes.BadCertificateRevoked), true, false },
        { nameof(StatusCodes.BadCertificateIssuerRevoked), true, false },
        { nameof(StatusCodes.BadCertificateRevocationUnknown), true, false },
        { nameof(StatusCodes.BadCertificateChainIncomplete), true, false }
    };

    [Theory]
    [MemberData(nameof(AcceptDecisions))]
    [Trait("Requirement", "FDS-OPC-08.1")]
    [Trait("Requirement", "FDS-OPC-08.2")]
    [Trait("Requirement", "FDS-OPC-08.5")]
    [Trait("Requirement", "FDS-OPC-08.7")]
    [Trait("Requirement", "FDS-OPC-08.8")]
    [Trait("Requirement", "SDS-OPC-55")]
    [Trait("Requirement", "SDS-OPC-56")]
    public void Accept_handler_accepts_only_an_untrusted_certificate_while_auto_accept_is_on(string statusCode, bool autoAccept, bool accepted)
    {
        var handler = OpcUaApplicationFactory.CreateAcceptHandler(new OpcUaSettings { AutoAcceptUntrustedCertificates = autoAccept });

        Assert.Equal(accepted, handler(null!, new ServiceResult((StatusCode)typeof(StatusCodes).GetField(statusCode)!.GetValue(null)!)));
    }
}
