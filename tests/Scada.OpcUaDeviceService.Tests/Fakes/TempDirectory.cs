using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Temporary directory for PKI and certificate files, deleted on dispose.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateDirectory(
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "scada-tests-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>Lists every file below the directory, relative to it.</summary>
    public string[] Files() => Directory.GetFiles(Path, "*", SearchOption.AllDirectories)
        .Select(f => System.IO.Path.GetRelativePath(Path, f)).Order().ToArray();

    /// <summary>Writes a self-signed RSA 2048 certificate with private key as a PKCS#12 file.</summary>
    public string WritePfx(string fileName, string password, DateTimeOffset? notAfter = null)
    {
        using var certificate = CreateCertificate("CN=Test", notAfter ?? DateTimeOffset.UtcNow.AddDays(30));
        var path = System.IO.Path.Combine(Path, fileName);
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pkcs12, password));
        return path;
    }

    /// <summary>Writes a certificate and its key in the layout of an SDK directory store.</summary>
    public string WriteStoreCertificate(string storePath, string name, DateTimeOffset notAfter)
    {
        using var certificate = CreateCertificate("CN=" + name, notAfter);
        var certs = Directory.CreateDirectory(System.IO.Path.Combine(storePath, "certs")).FullName;
        var keys = Directory.CreateDirectory(System.IO.Path.Combine(storePath, "private")).FullName;
        var der = System.IO.Path.Combine(certs, name + ".der");
        File.WriteAllBytes(der, certificate.Export(X509ContentType.Cert));
        File.WriteAllBytes(System.IO.Path.Combine(keys, name + ".pfx"), certificate.Export(X509ContentType.Pkcs12, string.Empty));
        return der;
    }

    private static X509Certificate2 CreateCertificate(string subject, DateTimeOffset notAfter)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(notAfter.AddDays(-400), notAfter);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a leftover temp directory does not affect other tests.
        }
    }
}
