using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.Endpoints;

/// <summary>
/// Machine description operations of the configuration interface under <c>/api/devices/{deviceId}</c>.
/// </summary>
internal static class MachineDescriptionEndpoints
{
    /// <summary>Maps the Machine description endpoints.</summary>
    // SDS-MD-21 — GET machine-description route
    public static IEndpointRouteBuilder MapMachineDescriptionEndpoints(this IEndpointRouteBuilder app)
    {
        var devices = app.MapGroup("/api/devices");
        devices.MapGet("/{deviceId:guid}/machine-description", GetAsync);
        return app;
    }

    // SDS-MD-22 — Read without tracking, 200 with MachineDescriptionDto
    private static async Task<IResult> GetAsync(Guid deviceId, ManagementDbContext db, CancellationToken cancellationToken)
    {
        // SDS-MD-24 — Missing or archived device
        if (!await db.Devices.AnyAsync(d => d.Id == deviceId, cancellationToken))
        {
            return ConfigurationResults.DeviceNotFound(deviceId);
        }

        var stored = await db.MachineDescriptions.AsNoTracking().FirstOrDefaultAsync(m => m.DeviceId == deviceId, cancellationToken);
        // SDS-MD-23, SDS-MD-31 — 404 when the device has no Machine description
        if (stored is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Machine description not found",
                detail: $"Device {deviceId} has no machine description.");
        }

        using var content = JsonDocument.Parse(stored.Content);
        return TypedResults.Ok(new MachineDescriptionDto(stored.ReportTime, content.RootElement.Clone()));
    }
}
