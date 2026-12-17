namespace Scada.ManagementService.Contracts;

/// <summary>
/// Body of <c>PUT /api/devices/{deviceId}/enabled</c>.
/// </summary>
// SDS-CFG-20 — Body { "isEnabled": bool } of the enabled request
internal sealed record DeviceEnabledRequest
{
    /// <summary>New enabled flag of the device.</summary>
    public required bool IsEnabled { get; init; }
}
