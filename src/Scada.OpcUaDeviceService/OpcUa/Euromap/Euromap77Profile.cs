using Scada.OpcUaDeviceService.OpcUa.Companion;

namespace Scada.OpcUaDeviceService.OpcUa.Euromap;

/// <summary>
/// The companion profile of EUROMAP 77 (OPC 40077).
/// </summary>
internal static class Euromap77Profile
{
    /// <summary>The one companion profile of EUROMAP 77.</summary>
    // SDS-EMAP-139 — EUROMAP 77 profile from the EuromapIds constants
    internal static CompanionProfile Instance { get; } = new(
        EuromapIds.DeviceSet,
        // SDS-EMAP-141 — Interface type IMM_MES_InterfaceType
        EuromapIds.ImmMesInterfaceType,
        // SDS-EMAP-142 — MachineInformation and its properties
        EuromapIds.MachineInformation,
        EuromapIds.MachineInformationProperties,
        // SDS-EMAP-143, SDS-EMAP-144, SDS-EMAP-152 — Moulds, InjectionUnits, PowerUnits containers
        [
            new PlaceholderContainer(EuromapIds.Moulds, EuromapIds.MouldType, EuromapIds.MouldIsPresent,
                new NestedContainer(EuromapIds.MouldTemperatureZones, EuromapIds.TemperatureZoneType)),
            new PlaceholderContainer(EuromapIds.InjectionUnits, EuromapIds.InjectionUnitType, EuromapIds.InjectionUnitIsPresent,
                new NestedContainer(EuromapIds.InjectionUnitTemperatureZones, EuromapIds.TemperatureZoneType)),
            new PlaceholderContainer(EuromapIds.PowerUnits, EuromapIds.PowerUnitType, null, null)
        ],
        // SDS-EMAP-145, SDS-EMAP-146 — Basic mandatory, Jobs and datasets optional
        [
            new ProfileFacet(EuromapIds.BasicFacet, Mandatory: true),
            new ProfileFacet(EuromapIds.JobsFacet, Mandatory: false),
            new ProfileFacet(EuromapIds.ProductionDatasetManagementFacet, Mandatory: false)
        ]);
}
