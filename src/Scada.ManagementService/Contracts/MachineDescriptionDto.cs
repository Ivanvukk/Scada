using System.Text.Json;

namespace Scada.ManagementService.Contracts;

/// <summary>
/// Response body of <c>GET /api/devices/{deviceId}/machine-description</c>.
/// </summary>
/// <param name="ReportTime">UTC time at which the device service completed the discovery.</param>
/// <param name="Content">The stored discovery result message as JSON.</param>
// SDS-MD-22 — Report time and content of a Machine description
internal sealed record MachineDescriptionDto(DateTime ReportTime, JsonElement Content);
