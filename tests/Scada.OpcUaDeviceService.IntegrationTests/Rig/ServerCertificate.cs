using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// Application certificate for OPC PLC, made at test start and installed with OPC PLC's <c>--af</c> and <c>--pk</c> options.
/// It holds the host the service dials (<c>127.0.0.1</c>), so the service's host name check passes, without adding that host
/// to <c>--cdn</c>: OPC PLC advertises every <c>--cdn</c> name, and an advertised host equal to the dialled one bypasses the proxy.
/// </summary>
internal sealed class ServerCertificate
{
    private ServerCertificate(byte[] der, string privateKeyPem)
    {
        Der = der;
        PrivateKeyPem = privateKeyPem;
    }

    /// <summary>DER bytes of the certificate, copied into each test's trusted store.</summary>
    public byte[] Der { get; }

    /// <summary>PKCS#8 PEM private key of the certificate.</summary>
    public string PrivateKeyPem { get; }

    /// <summary>Creates a self-signed RSA 2048 SHA-256 certificate for one OPC PLC.</summary>
    /// <param name="hostName">Host name of the OPC PLC container. OPC PLC's application URI is <c>urn:OpcPlc:{host name}</c>.</param>
    /// <param name="dnsNames">Further host names of the certificate, besides <paramref name="hostName"/>, <c>127.0.0.1</c>, and <c>::1</c>.</param>
    public static ServerCertificate Create(string hostName, IEnumerable<string> dnsNames)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=OpcPlc, O=OPC Foundation", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddUri(new Uri($"urn:OpcPlc:{hostName}"));
        names.AddDnsName(hostName);
        foreach (var dnsName in dnsNames)
        {
            names.AddDnsName(dnsName);
        }

        names.AddIpAddress(IPAddress.Loopback);
        names.AddIpAddress(IPAddress.IPv6Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation | X509KeyUsageFlags.KeyEncipherment
            | X509KeyUsageFlags.DataEncipherment | X509KeyUsageFlags.KeyCertSign, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            [new Oid("1.3.6.1.5.5.7.3.1"), new Oid("1.3.6.1.5.5.7.3.2")], false));
        var subjectKeyId = new X509SubjectKeyIdentifierExtension(request.PublicKey, false);
        request.CertificateExtensions.Add(subjectKeyId);
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromSubjectKeyIdentifier(subjectKeyId));

        var now = DateTimeOffset.UtcNow;
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(30));
        return new ServerCertificate(certificate.Export(X509ContentType.Cert), key.ExportPkcs8PrivateKeyPem());
    }
}
