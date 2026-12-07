using System.Security.Cryptography.X509Certificates;
using Opc.Ua;
using Opc.Ua.Security.Certificates;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Supplies a user certificate with private key loaded from a .pfx file,
/// so user certificates do not have to be imported into an OPC UA certificate store.
/// </summary>
public sealed class PfxCertificateProvider : ICertificateProvider
{
    private readonly Certificate _certificate;

    /// <summary>
    /// Loads the certificate.
    /// </summary>
    /// <param name="path">Path to the .pfx file.</param>
    /// <param name="password">Password of the .pfx file, if any.</param>
    public PfxCertificateProvider(string path, string? password)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("User certificate file not found.", path);
        }

        _certificate = new Certificate(path, password ?? string.Empty, X509KeyStorageFlags.EphemeralKeySet);
        Identifier = new CertificateIdentifier { Thumbprint = _certificate.Thumbprint };
    }

    /// <summary>
    /// Identifier of the loaded certificate.
    /// </summary>
    public CertificateIdentifier Identifier { get; }

    /// <inheritdoc />
    public ValueTask<Certificate?> GetPrivateKeyCertificateAsync(CertificateIdentifier identifier,
        ICertificatePasswordProvider? passwordProvider, string? applicationUri, CancellationToken ct)
        => ValueTask.FromResult(Matches(identifier.Thumbprint) ? _certificate.AddRef() : null);

    /// <inheritdoc />
    public Certificate? TryGetPrivateKeyCertificate(string thumbprint)
        => Matches(thumbprint) ? _certificate.AddRef() : null;

    private bool Matches(string? thumbprint)
        => string.Equals(thumbprint, _certificate.Thumbprint, StringComparison.OrdinalIgnoreCase);
}
