using Microsoft.Extensions.Options;
using Opc.Ua;
using Opc.Ua.Configuration;
using Opc.Ua.Security.Certificates;

namespace Scada.OpcUaDeviceService.OpcUa.Security;

/// <summary>
/// Creates the OPC UA client application configuration and makes sure
/// the application instance certificate exists.
/// </summary>
public sealed class OpcUaApplicationFactory(
    IHostEnvironment environment,
    IOptions<OpcUaOptions> options,
    ITelemetryContext telemetry,
    TimeProvider timeProvider)
{
    internal const string ApplicationName = "Scada.OpcUaDeviceService";

    // SDS-OPC-45 — RSA key size of the application certificate
    internal const ushort CertificateKeySize = 2048;

    // SDS-OPC-51 — Certificate lifetime of 12 months
    internal const ushort CertificateLifeTimeInMonths = 12;

    // SDS-OPC-52 — Renewal threshold of 7 days
    internal static readonly TimeSpan RenewalThreshold = TimeSpan.FromDays(7);

    /// <summary>
    /// Absolute root of the certificate stores.
    /// </summary>
    internal string PkiRoot => options.Value.ResolvePkiRoot(environment.ContentRootPath);

    /// <summary>
    /// Builds the client configuration for the given device settings.
    /// </summary>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-44 — Runs before every connection attempt
    public async Task<ApplicationConfiguration> CreateAsync(OpcUaSettings settings, CancellationToken cancellationToken)
    {
        var pkiRoot = PkiRoot;

        var application = new ApplicationInstance(telemetry)
        {
            ApplicationName = ApplicationName,
            ApplicationType = ApplicationType.Client
        };

        var configuration = await application
            // SDS-OPC-47 — Application URI urn:{host}:Scada.OpcUaDeviceService
            .Build($"urn:{Utils.GetHostName()}:{ApplicationName}", "urn:scada:OpcUaDeviceService")
            .AsClient()
            // SDS-OPC-57, SDS-OPC-58 — Trusted, issuer, and rejected stores under the PKI root
            .AddSecurityConfiguration(ApplicationCertificates(pkiRoot), pkiRoot)
            // SDS-OPC-54 — SDK auto-accept off, decided by the accept handler
            .SetAutoAcceptUntrustedCertificates(false)
            // SDS-OPC-58 — Unknown revocation status is rejected
            .SetRejectUnknownRevocationStatus(true)
            // SDS-OPC-45 — 2048-bit RSA key
            .SetMinimumCertificateKeySize(CertificateKeySize)
            .CreateAsync(cancellationToken);

        DeleteExpiringCertificates(pkiRoot);

        // SDS-OPC-44, SDS-OPC-51 — Create a missing certificate, valid 12 months
        var hasCertificate = await application.CheckApplicationInstanceCertificatesAsync(
            silent: true, lifeTimeInMonths: CertificateLifeTimeInMonths, cancellationToken);
        if (!hasCertificate)
        {
            throw new InvalidOperationException("OPC UA application instance certificate is not valid.");
        }

        // SDS-OPC-54 — Acceptance decided by the accept handler
        configuration.CertificateManager.AcceptError = CreateAcceptHandler(settings);

        return configuration;
    }

    /// <summary>
    /// Returns the one application certificate of the client.
    /// </summary>
    /// <param name="pkiRoot">Absolute PKI root.</param>
    // SDS-OPC-45 — One RsaSha256 certificate replaces the default set
    internal static CertificateIdentifier[] ApplicationCertificates(string pkiRoot) =>
    [
        new CertificateIdentifier
        {
            StoreType = CertificateStoreType.Directory,
            StorePath = Path.Combine(pkiRoot, "own"),
            // SDS-OPC-46 — Subject CN=Scada.OpcUaDeviceService, DC={host}
            SubjectName = $"CN={ApplicationName}, DC={Utils.GetHostName()}",
            CertificateType = ObjectTypeIds.RsaSha256ApplicationCertificateType
        }
    ];

    /// <summary>
    /// Deletes every application certificate that expires in less than 7 days, so a new one is created.
    /// </summary>
    /// <param name="pkiRoot">Absolute PKI root.</param>
    // SDS-OPC-52 — Delete a certificate less than 7 days from expiry
    internal void DeleteExpiringCertificates(string pkiRoot)
    {
        var renewBefore = timeProvider.GetUtcNow().UtcDateTime + RenewalThreshold;
        foreach (var entry in ApplicationCertificateFiles.Read(pkiRoot))
        {
            if (entry.NotAfter < renewBefore)
            {
                ApplicationCertificateFiles.Delete(pkiRoot, entry.Path);
            }
        }
    }

    /// <summary>
    /// Creates the handler that decides whether one server certificate validation error is accepted.
    /// </summary>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <returns>The handler for <c>ICertificateManager.AcceptError</c>.</returns>
    // SDS-OPC-55, SDS-OPC-56 — Accept only Untrusted, only while auto-accept is on
    internal static Func<Certificate, ServiceResult, bool> CreateAcceptHandler(OpcUaSettings settings)
    {
        var autoAccept = settings.AutoAcceptUntrustedCertificates;
        return (_, error) => autoAccept && error.StatusCode == StatusCodes.BadCertificateUntrusted;
    }
}
