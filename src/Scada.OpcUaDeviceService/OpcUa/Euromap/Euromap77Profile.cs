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
        // SDS-CMP-111 — CompanionProfile.DeviceSet stays, from DiIds
        DiIds.DeviceSet,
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
        // SDS-EMAP-145 — Facet URIs Basic, Jobs, ProductionDatasetManagement
        [EuromapIds.BasicFacet, EuromapIds.JobsFacet, EuromapIds.ProductionDatasetManagementFacet],
        // SDS-EMAP-154 — Variable list: IMM2MES and GeneralTypes namespaces
        [EuromapIds.Imm2MesNamespace, EuromapIds.GeneralTypesNamespace],
        [
            // SDS-EMAP-147 — LogbookEventType and CycleParametersEventType
            EuromapIds.LogbookEventType,
            EuromapIds.CycleParametersEventType,
            // SDS-EMAP-47 — MessageConditionType, HelpOffNormalAlarmType, MonitoredParameterAlarmType
            EuromapIds.MessageConditionType,
            EuromapIds.HelpOffNormalAlarmType,
            EuromapIds.MonitoredParameterAlarmType
        ]);
}
