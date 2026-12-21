using Microsoft.EntityFrameworkCore;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.Endpoints;

/// <summary>
/// Configuration endpoint from which a device service loads its device and tags.
/// </summary>
internal static class ConfigurationEndpoint
{
    /// <summary>Maps the configuration endpoint.</summary>
    // SDS-CFG-50 — GET /api/devices/{deviceId:guid}/configuration
    public static IEndpointRouteBuilder MapConfigurationEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/devices/{deviceId:guid}/configuration", GetAsync);
        return app;
    }

    // SDS-CFG-51, SDS-CFG-52, SDS-CFG-55 — Device and its tags read from the database per call
    private static async Task<IResult> GetAsync(Guid deviceId, ManagementDbContext db, CancellationToken cancellationToken)
    {
        // SDS-CFG-54 — 404 ProblemDetails for a missing or archived device
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId, cancellationToken);
        if (device is null)
        {
            return ConfigurationResults.DeviceNotFound(deviceId);
        }

        // SDS-CFG-56, SDS-CFG-57, SDS-CFG-64 — One untracked projected query, null-device tags never match
        var tags = await db.Tags.AsNoTracking()
            .Where(t => t.DeviceId == deviceId)
            .Select(t => ConfigurationMapper.ToDto(t))
            .ToListAsync(cancellationToken);

        // SDS-CFG-53 — Serialized with the options of SDS-CFG-03
        return TypedResults.Ok(new ConfigurationDocument(ConfigurationMapper.ToDto(device), tags));
    }
}
