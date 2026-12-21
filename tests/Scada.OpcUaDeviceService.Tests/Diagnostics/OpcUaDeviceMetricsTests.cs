using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Diagnostics;

public sealed class OpcUaDeviceMetricsTests
{
    [Theory]
    [InlineData(DeviceState.Stopped, 0)]
    [InlineData(DeviceState.Connected, 2)]
    [InlineData(DeviceState.Misconfigured, 5)]
    [Trait("Requirement", "FDS-OPC-21.1")]
    [Trait("Requirement", "SDS-OPC-147")]
    [Trait("Requirement", "SDS-OPC-148")]
    [Trait("Requirement", "SDS-OPC-280")]
    public void Device_state_gauge_reports_the_state_as_its_integer_value(DeviceState state, int expected)
    {
        using var factory = new FakeMeterFactory();
        factory.CreateMetrics(() => state);
        using var recorder = new MetricRecorder(factory);

        recorder.ObserveGauges();

        Assert.Equal([(double)expected], recorder.Values(OpcUaDeviceMetrics.DeviceStateName));
        Assert.Equal(OpcUaDeviceMetrics.MeterName, Assert.Single(factory.Meters).Name);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-21.4")]
    [Trait("Requirement", "SDS-OPC-151")]
    [Trait("Requirement", "SDS-OPC-280")]
    public void Every_entry_at_error_or_higher_increments_the_error_counter()
    {
        using var factory = new FakeMeterFactory();
        using var provider = new ErrorCountingLoggerProvider(factory.CreateMetrics());
        using var recorder = new MetricRecorder(factory);
        var logger = provider.CreateLogger("Any");

        logger.LogWarning("warning");
        logger.LogError("error");
        logger.LogCritical("critical");
        logger.LogInformation("information");

        Assert.Equal([1.0, 1.0], recorder.Values(OpcUaDeviceMetrics.ErrorsName));
    }
}
