using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Scada.OpcUaDeviceService.OpcUa.Security;

/// <summary>
/// Reads and deletes the application certificate files of the directory store <c>{PkiRoot}/own</c>.
/// </summary>
// SDS-OPC-52, SDS-OPC-53 — Read and delete own certificate files
internal static class ApplicationCertificateFiles
{
    /// <summary>
    /// One application certificate file and its expiry.
    /// </summary>
    /// <param name="Path">Path of the public certificate (<c>.der</c>) file.</param>
    /// <param name="NotAfter">End of the validity period in UTC.</param>
    internal readonly record struct Entry(string Path, DateTime NotAfter);

    /// <summary>
    /// Returns every readable certificate in <c>{pkiRoot}/own/certs</c>.
    /// </summary>
    /// <param name="pkiRoot">Absolute PKI root.</param>
    /// <returns>The certificates found, empty when the store does not exist.</returns>
    public static List<Entry> Read(string pkiRoot)
    {
        var entries = new List<Entry>();
        var certs = Path.Combine(pkiRoot, "own", "certs");
        if (!Directory.Exists(certs))
        {
            return entries;
        }

        foreach (var file in Directory.EnumerateFiles(certs, "*.der"))
        {
            try
            {
                using var certificate = X509CertificateLoader.LoadCertificateFromFile(file);
                entries.Add(new Entry(file, certificate.NotAfter.ToUniversalTime()));
            }
            catch (CryptographicException)
            {
                // Not a certificate: the SDK ignores it as well.
            }
        }

        return entries;
    }

    /// <summary>
    /// Deletes a certificate file and the private key files with the same name in <c>{pkiRoot}/own/private</c>.
    /// </summary>
    /// <param name="pkiRoot">Absolute PKI root.</param>
    /// <param name="certificatePath">Path of the <c>.der</c> file returned by <see cref="Read"/>.</param>
    public static void Delete(string pkiRoot, string certificatePath)
    {
        var privateKeys = Path.Combine(pkiRoot, "own", "private");
        if (Directory.Exists(privateKeys))
        {
            foreach (var key in Directory.EnumerateFiles(privateKeys, Path.GetFileNameWithoutExtension(certificatePath) + ".*"))
            {
                File.Delete(key);
            }
        }

        File.Delete(certificatePath);
    }
}
