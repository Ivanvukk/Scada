using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Scada.EventService.Diagnostics;

/// <summary>
/// Path and check selection of the liveness endpoint.
/// </summary>
public static class HealthEndpoints
{
    /// <summary>
    /// Liveness endpoint path.
    /// </summary>
    public const string LivePath = "/health/live";

    /// <summary>
    /// Options of the liveness endpoint, which runs no check and so reports live while the host runs.
    /// </summary>
    // SDS-EVT-37 — Live predicate excludes every registered check
    public static HealthCheckOptions Live { get; } = new() { Predicate = static _ => false };

    /// <summary>
    /// Maps the liveness endpoint.
    /// </summary>
    /// <param name="endpoints">Endpoint route builder of the application.</param>
    // SDS-EVT-36 — Map /health/live with MapHealthChecks
    public static void MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
        => endpoints.MapHealthChecks(LivePath, Live);
}
