using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Diagnostics;

namespace Scada.OpcUaDeviceService.Tests.Diagnostics;

public sealed class HealthEndpointsTests
{
    private static HealthCheckRegistration Registration(params string[] tags)
        => new("check", _ => null!, HealthStatus.Unhealthy, tags);

    [Theory]
    [InlineData(DeviceState.Stopped)]
    [InlineData(DeviceState.Connecting)]
    [InlineData(DeviceState.Connected)]
    [InlineData(DeviceState.Faulted)]
    [InlineData(DeviceState.Misconfigured)]
    [Trait("Requirement", "FDS-OPC-20.4")]
    [Trait("Requirement", "SDS-OPC-144")]
    public void Ready_is_healthy_only_while_connected(DeviceState state)
    {
        var expected = state == DeviceState.Connected ? HealthStatus.Healthy : HealthStatus.Unhealthy;

        Assert.Equal(expected, DeviceStateHealthCheck.Evaluate(state).Status);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.4")]
    [Trait("Requirement", "FDS-OPC-20.5")]
    [Trait("Requirement", "SDS-OPC-143")]
    [Trait("Requirement", "SDS-OPC-144")]
    [Trait("Requirement", "SDS-OPC-145")]
    public void Live_runs_no_check_and_ready_runs_the_checks_tagged_ready()
    {
        var ready = Registration(DeviceStateHealthCheck.ReadyTag);
        var other = Registration();

        Assert.False(HealthEndpoints.Live.Predicate!(ready));
        Assert.False(HealthEndpoints.Live.Predicate!(other));
        Assert.True(HealthEndpoints.Ready.Predicate!(ready));
        Assert.False(HealthEndpoints.Ready.Predicate!(other));
        Assert.Equal(("/health/live", "/health/ready"), (HealthEndpoints.LivePath, HealthEndpoints.ReadyPath));
    }
}
