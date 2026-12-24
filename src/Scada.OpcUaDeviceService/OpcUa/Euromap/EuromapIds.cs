using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa.Companion;

namespace Scada.OpcUaDeviceService.OpcUa.Euromap;

/// <summary>
/// NodeIds, BrowseNames, and facet strings of the EUROMAP namespaces (DI constants are in DiIds), from the NodeSet files of
/// OPC 40083 v1.03 and OPC 40077 v1.01 and from the profile table of OPC 40077. NodeIds carry the namespace URI, never an index.
/// </summary>
internal static class EuromapIds
{
    /// <summary>Namespace URI of OPC 40083 (plastics and rubber general types).</summary>
    internal const string GeneralTypesNamespace = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/";

    /// <summary>Namespace URI of OPC 40077 (EUROMAP 77).</summary>
    internal const string Imm2MesNamespace = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/";

    /// <summary>IMM_MES_InterfaceType.</summary>
    // SDS-CMP-29 — Type an IMM interface is an instance of
    internal static readonly ExpandedNodeId ImmMesInterfaceType = ExpandedNodeId.Parse("nsu=" + Imm2MesNamespace + ";i=1007");

    /// <summary>MouldType of OPC 40083.</summary>
    // SDS-CMP-33 — Placeholder type of the moulds
    internal static readonly ExpandedNodeId MouldType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1029");

    /// <summary>InjectionUnitType of OPC 40077.</summary>
    // SDS-CMP-33 — Placeholder type of the injection units
    internal static readonly ExpandedNodeId InjectionUnitType = ExpandedNodeId.Parse("nsu=" + Imm2MesNamespace + ";i=1028");

    /// <summary>PowerUnitType of OPC 40083.</summary>
    // SDS-CMP-33 — Placeholder type of the power units
    internal static readonly ExpandedNodeId PowerUnitType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1033");

    /// <summary>BrowseName of the MachineInformation object of an IMM interface.</summary>
    // SDS-CMP-30 — MachineInformation object of an IMM interface
    internal static readonly (string? NamespaceUri, string Name) MachineInformation = (Imm2MesNamespace, "MachineInformation");

    /// <summary>BrowseNames of the MachineInformation properties declared by IMM_MES_InterfaceType.</summary>
    // SDS-CMP-30 — MachineInformation properties of IMM_MES_InterfaceType
    internal static readonly (string? NamespaceUri, string Name)[] MachineInformationProperties =
    [
        (DiIds.DiNamespace, "AssetId"),
        (DiIds.DiNamespace, "ComponentName"),
        (GeneralTypesNamespace, "ControllerName"),
        (DiIds.DiNamespace, "DeviceClass"),
        (DiIds.DiNamespace, "DeviceManual"),
        (DiIds.DiNamespace, "DeviceRevision"),
        (DiIds.DiNamespace, "HardwareRevision"),
        (DiIds.DiNamespace, "Manufacturer"),
        (DiIds.DiNamespace, "ManufacturerUri"),
        (DiIds.DiNamespace, "Model"),
        (DiIds.DiNamespace, "ProductCode"),
        (DiIds.DiNamespace, "ProductInstanceUri"),
        (DiIds.DiNamespace, "RevisionCounter"),
        (DiIds.DiNamespace, "SerialNumber"),
        (DiIds.DiNamespace, "SoftwareRevision"),
        (GeneralTypesNamespace, "SupportedLogbookEvents")
    ];

    /// <summary>BrowseName of the Moulds container.</summary>
    // SDS-CMP-33, SDS-CMP-37 — Moulds container
    internal static readonly (string? NamespaceUri, string Name) Moulds = (Imm2MesNamespace, "Moulds");

    /// <summary>BrowseName of the InjectionUnits container.</summary>
    // SDS-CMP-33, SDS-CMP-37 — InjectionUnits container
    internal static readonly (string? NamespaceUri, string Name) InjectionUnits = (Imm2MesNamespace, "InjectionUnits");

    /// <summary>BrowseName of the PowerUnits container.</summary>
    // SDS-CMP-33, SDS-CMP-37 — PowerUnits container
    internal static readonly (string? NamespaceUri, string Name) PowerUnits = (Imm2MesNamespace, "PowerUnits");

    /// <summary>BrowseName of the IsPresent property of a mould (MouldType of OPC 40083).</summary>
    // SDS-CMP-34 — IsPresent of a mould
    internal static readonly (string? NamespaceUri, string Name) MouldIsPresent = (GeneralTypesNamespace, "IsPresent");

    /// <summary>BrowseName of the IsPresent property of an injection unit (InjectionUnitType of OPC 40077).</summary>
    // SDS-CMP-34 — IsPresent of an injection unit
    internal static readonly (string? NamespaceUri, string Name) InjectionUnitIsPresent = (Imm2MesNamespace, "IsPresent");

    /// <summary>TemperatureZoneType of OPC 40083.</summary>
    // SDS-EMAP-123 — Type of a temperature zone
    internal static readonly ExpandedNodeId TemperatureZoneType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1030");

    /// <summary>BrowseName of the TemperatureZones object of a mould (MouldType of OPC 40083).</summary>
    // SDS-EMAP-123 — TemperatureZones of a mould
    internal static readonly (string? NamespaceUri, string Name) MouldTemperatureZones = (GeneralTypesNamespace, "TemperatureZones");

    /// <summary>BrowseName of the TemperatureZones object of an injection unit (InjectionUnitType of OPC 40077).</summary>
    // SDS-EMAP-123 — TemperatureZones of an injection unit
    internal static readonly (string? NamespaceUri, string Name) InjectionUnitTemperatureZones = (Imm2MesNamespace, "TemperatureZones");


    /// <summary>LogbookEventType of OPC 40083.</summary>
    // SDS-EMAP-147 — Event type of the logbook events
    internal static readonly ExpandedNodeId LogbookEventType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1011");

    /// <summary>CycleParametersEventType of OPC 40083.</summary>
    // SDS-EMAP-147 — Event type of the cycle parameters events
    internal static readonly ExpandedNodeId CycleParametersEventType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1038");

    /// <summary>MessageConditionType of OPC 40083.</summary>
    // SDS-EMAP-47 — Condition type of the machine messages
    internal static readonly ExpandedNodeId MessageConditionType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1004");

    /// <summary>HelpOffNormalAlarmType of OPC 40083.</summary>
    // SDS-EMAP-47 — Alarm type of the help requests
    internal static readonly ExpandedNodeId HelpOffNormalAlarmType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1052");

    /// <summary>MonitoredParameterAlarmType of OPC 40083.</summary>
    // SDS-EMAP-47 — Alarm type of the monitored parameters
    internal static readonly ExpandedNodeId MonitoredParameterAlarmType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1070");

    /// <summary>Profile URI of the OPC 40077 Basic Server Profile.</summary>
    // SDS-CMP-35, SDS-EMAP-145 — Facet URI of Basic
    internal const string BasicFacet = "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Basic";

    /// <summary>Profile URI of the OPC 40077 Jobs Server Facet.</summary>
    // SDS-CMP-35, SDS-EMAP-145 — Facet URI of Jobs
    internal const string JobsFacet = "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Jobs";

    /// <summary>Profile URI of the OPC 40077 ProductionDatasetManagement Server Facet.</summary>
    // SDS-CMP-35, SDS-EMAP-145 — Facet URI of ProductionDatasetManagement
    internal const string ProductionDatasetManagementFacet = "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/ProductionDatasetManagement";

    /// <summary>BrowseName of the Jobs object of an IMM interface.</summary>
    // SDS-EMAP-148 — Object of the Jobs facet
    internal static readonly (string? NamespaceUri, string Name) Jobs = (Imm2MesNamespace, "Jobs");

    /// <summary>BrowseName of the ProductionDatasetManagement object of an IMM interface.</summary>
    // SDS-EMAP-148 — Object of the ProductionDatasetManagement facet
    internal static readonly (string? NamespaceUri, string Name) ProductionDatasetManagement = (Imm2MesNamespace, "ProductionDatasetManagement");

    /// <summary>RequestJobListEventType of OPC 40083.</summary>
    // SDS-EMAP-45 — Job list request events
    internal static readonly ExpandedNodeId RequestJobListEventType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1027");

    /// <summary>RequestCyclicJobListEventType of OPC 40083.</summary>
    // SDS-EMAP-45 — Cyclic job list request events
    internal static readonly ExpandedNodeId RequestCyclicJobListEventType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1028");

    /// <summary>RequestCyclicJobWriteEventType of OPC 40083.</summary>
    // SDS-EMAP-45 — Cyclic job write request events
    internal static readonly ExpandedNodeId RequestCyclicJobWriteEventType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1025");

    /// <summary>RequestProductionDatasetListEventType of OPC 40083.</summary>
    // SDS-EMAP-44 — Production dataset list request events
    internal static readonly ExpandedNodeId RequestProductionDatasetListEventType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1040");

    /// <summary>RequestProductionDatasetReadEventType of OPC 40083.</summary>
    // SDS-EMAP-44 — Production dataset read request events
    internal static readonly ExpandedNodeId RequestProductionDatasetReadEventType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1006");

    /// <summary>RequestProductionDatasetWriteEventType of OPC 40083.</summary>
    // SDS-EMAP-44 — Production dataset write request events
    internal static readonly ExpandedNodeId RequestProductionDatasetWriteEventType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1007");
}
