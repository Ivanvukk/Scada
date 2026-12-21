using Scada.Domain.Tags;

namespace Scada.ManagementService.Contracts;

/// <summary>
/// Tag configuration as sent and returned by the configuration interface. Property names follow <see cref="Tag"/>.
/// </summary>
// SDS-CFG-30, SDS-CFG-58 — Tag configuration fields with nullable DeviceId
internal sealed record TagDto(
    Guid Id,
    Guid? DeviceId,
    string Name,
    string Description,
    TagType TagType,
    DataAccess DataAccess,
    DataType DataType,
    string Address,
    string EngineeringUnit,
    double? RawMin,
    double? RawMax,
    double? ScaledMin,
    double? ScaledMax,
    int DecimalPlaces,
    int ScanRate,
    double Deadband,
    bool IsEnabled);
