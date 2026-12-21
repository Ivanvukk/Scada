using Microsoft.Extensions.Options;
using Scada.OpcUaDeviceService.Diagnostics;

namespace Scada.OpcUaDeviceService.OpcUa.Security;

/// <summary>
/// Warns once a day while the application certificate expires in 30 days or less.
/// </summary>
// SDS-OPC-53, SDS-OPC-279 — Daily certificate expiry check, device id via resource attribute
public sealed class CertificateExpiryMonitor(
    IHostEnvironment environment,
    IOptions<OpcUaOptions> options,
    TimeProvider timeProvider,
    ILogger<CertificateExpiryMonitor> logger) : BackgroundService
{
    // SDS-OPC-53 — 24 h check period
    internal static readonly TimeSpan CheckPeriod = TimeSpan.FromHours(24);

    // SDS-OPC-53 — Warn from 30 days before expiry
    internal static readonly TimeSpan WarningWindow = TimeSpan.FromDays(30);

    /// <inheritdoc />
    // SDS-OPC-53 — Check at start, then on each timer tick
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckPeriod, timeProvider);
        do
        {
            Check();
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs a warning for each application certificate that expires in 30 days or less. Never throws.
    /// </summary>
    internal void Check()
    {
        try
        {
            var warnFrom = timeProvider.GetUtcNow().UtcDateTime + WarningWindow;
            foreach (var entry in ApplicationCertificateFiles.Read(options.Value.ResolvePkiRoot(environment.ContentRootPath)))
            {
                if (entry.NotAfter <= warnFrom)
                {
                    OpcUaLog.ApplicationCertificateExpiring(logger, entry.NotAfter);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Checking the application certificate expiry failed");
        }
    }
}
