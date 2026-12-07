using Opc.Ua;
using Opc.Ua.Configuration;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Creates the OPC UA client application configuration and makes sure
/// the application instance certificate exists.
/// </summary>
public sealed class OpcUaApplicationFactory(IHostEnvironment environment, ITelemetryContext telemetry)
{
    private const string ApplicationName = "Scada.OpcUaDeviceService";

    /// <summary>
    /// Builds the client configuration for the given device settings.
    /// </summary>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<ApplicationConfiguration> CreateAsync(OpcUaSettings settings, CancellationToken cancellationToken)
    {
        var pkiRoot = Path.Combine(environment.ContentRootPath, "pki");

        var application = new ApplicationInstance(telemetry)
        {
            ApplicationName = ApplicationName,
            ApplicationType = ApplicationType.Client
        };

        var configuration = await application
            .Build($"urn:{Utils.GetHostName()}:{ApplicationName}", "urn:scada:OpcUaDeviceService")
            .AsClient()
            .AddSecurityConfiguration(
                ApplicationConfigurationBuilder.CreateDefaultApplicationCertificates(
                    $"CN={ApplicationName}, DC={Utils.GetHostName()}",
                    CertificateStoreType.Directory,
                    Path.Combine(pkiRoot, "own")),
                pkiRoot)
            .SetAutoAcceptUntrustedCertificates(settings.AutoAcceptUntrustedCertificates)
            .CreateAsync(cancellationToken);

        var hasCertificate = await application.CheckApplicationInstanceCertificatesAsync(
            silent: true, lifeTimeInMonths: null, cancellationToken);
        if (!hasCertificate)
        {
            throw new InvalidOperationException("OPC UA application instance certificate is not valid.");
        }

        return configuration;
    }
}
