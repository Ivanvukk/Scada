using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Security;

public sealed class CertificateExpiryMonitorTests : IDisposable
{
    private readonly TempDirectory _contentRoot = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly ListLogger<CertificateExpiryMonitor> _log = new();

    public void Dispose() => _contentRoot.Dispose();

    private CertificateExpiryMonitor Monitor()
        => new(new HostingEnvironment { ContentRootPath = _contentRoot.Path }, Options.Create(new OpcUaOptions()), _time, _log);

    private void WriteCertificate(DateTimeOffset notAfter)
        => _contentRoot.WriteStoreCertificate(Path.Combine(_contentRoot.Path, "pki", "own"), "app", notAfter);

    [Theory]
    [InlineData(31, 0)]
    [InlineData(30, 1)]
    [InlineData(1, 1)]
    [Trait("Requirement", "FDS-OPC-07.8")]
    [Trait("Requirement", "SDS-OPC-53")]
    public void Warning_is_logged_only_while_expiry_is_30_days_or_less_away(int days, int warnings)
    {
        WriteCertificate(_time.GetUtcNow().AddDays(days));

        Monitor().Check();

        Assert.Equal(warnings, _log.Count(LogLevel.Warning));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.8")]
    [Trait("Requirement", "SDS-OPC-53")]
    public void Warning_names_the_expiry_date()
    {
        var notAfter = _time.GetUtcNow().AddDays(20);
        WriteCertificate(notAfter);

        Monitor().Check();

        Assert.Contains(notAfter.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss"), Assert.Single(_log.Entries).Message);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.8")]
    [Trait("Requirement", "SDS-OPC-53")]
    public async Task Warning_is_repeated_once_every_24_h()
    {
        WriteCertificate(_time.GetUtcNow().AddDays(20));
        using var monitor = Monitor();

        await monitor.StartAsync(CancellationToken.None);
        await _log.NextAsync(LogLevel.Warning);

        _time.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, _log.Count(LogLevel.Warning));
        _time.Advance(TimeSpan.FromMilliseconds(1));
        await _log.NextAsync(LogLevel.Warning);

        await monitor.StopAsync(CancellationToken.None);
        Assert.Equal(2, _log.Count(LogLevel.Warning));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-07.8")]
    [Trait("Requirement", "SDS-OPC-53")]
    public void No_certificate_logs_no_warning()
    {
        Monitor().Check();

        Assert.Empty(_log.Entries);
    }
}
