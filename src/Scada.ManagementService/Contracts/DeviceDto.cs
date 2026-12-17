using Scada.Domain.Devices;

namespace Scada.ManagementService.Contracts;

/// <summary>
/// Device configuration as sent and returned by the configuration interface. Property names follow <see cref="Device"/>.
/// </summary>
// SDS-CFG-04 — Device configuration fields with Settings as JSON string
internal sealed record DeviceDto(
    Guid Id,
    string Name,
    string Description,
    DeviceType DeviceType,
    bool IsEnabled,
    int ReconnectPeriod,
    DeviceAuthentication Authentication,
    Guid? CredentialId,
    string Settings);
