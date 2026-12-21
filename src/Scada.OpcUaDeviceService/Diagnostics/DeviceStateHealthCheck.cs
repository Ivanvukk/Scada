using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Hosting;

namespace Scada.OpcUaDeviceService.Diagnostics;

/// <summary>
/// Readiness check: healthy only while the device is Connected.
/// </summary>
/// <param name="worker">Worker that holds the device state.</param>
// SDS-OPC-144 — Ready only while Connected
public sealed class DeviceStateHealthCheck(OpcUaDeviceWorker worker) : IHealthCheck
{
    /// <summary>
    /// Health check tag of the readiness endpoint.
    /// </summary>
    public const string ReadyTag = "ready";

    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(Evaluate(worker.State));

    /// <summary>
    /// Maps a device state to the readiness result.
    /// </summary>
    /// <param name="state">Current device state.</param>
    /// <returns>Healthy for Connected, Unhealthy for every other state including Misconfigured.</returns>
    // SDS-OPC-144 — Healthy for Connected, Unhealthy otherwise
    internal static HealthCheckResult Evaluate(DeviceState state) => state == DeviceState.Connected
        ? HealthCheckResult.Healthy($"Device state {state}")
        : HealthCheckResult.Unhealthy($"Device state {state}");
}
