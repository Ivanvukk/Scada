using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Scada.OpcUaDeviceService.Diagnostics;

/// <summary>
/// Paths and check selection of the liveness and readiness endpoints.
/// </summary>
public static class HealthEndpoints
{
    /// <summary>
    /// Liveness endpoint path.
    /// </summary>
    public const string LivePath = "/health/live";

    /// <summary>
    /// Readiness endpoint path.
    /// </summary>
    public const string ReadyPath = "/health/ready";

    /// <summary>
    /// Options of the liveness endpoint, which runs no check and so reports live in every device state.
    /// </summary>
    // SDS-OPC-145 — Live predicate excludes every registered check
    public static HealthCheckOptions Live { get; } = new() { Predicate = static _ => false };

    /// <summary>
    /// Options of the readiness endpoint, which runs only the checks tagged ready.
    /// </summary>
    // SDS-OPC-144 — Ready runs the checks tagged ready
    public static HealthCheckOptions Ready { get; } = new() { Predicate = static registration => registration.Tags.Contains(DeviceStateHealthCheck.ReadyTag) };

    /// <summary>
    /// Maps the liveness and readiness endpoints.
    /// </summary>
    /// <param name="endpoints">Endpoint route builder of the application.</param>
    // SDS-OPC-143 — Map /health/live and /health/ready with MapHealthChecks
    public static void MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks(LivePath, Live);
        endpoints.MapHealthChecks(ReadyPath, Ready);
    }
}
