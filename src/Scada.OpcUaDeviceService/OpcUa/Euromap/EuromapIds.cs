using Opc.Ua;

namespace Scada.OpcUaDeviceService.OpcUa.Euromap;

/// <summary>
/// NodeIds, BrowseNames, and facet strings of the companion namespaces, from the NodeSet files of OPC 10000-100 (DI),
/// OPC 40083 v1.03, and OPC 40077 v1.01, and the profile table of OPC 40077. NodeIds carry the namespace URI, never an index.
/// </summary>
internal static class EuromapIds
{
    /// <summary>Namespace URI of OPC 10000-100 (DI).</summary>
    internal const string DiNamespace = "http://opcfoundation.org/UA/DI/";

    /// <summary>Namespace URI of OPC 40083 (plastics and rubber general types).</summary>
    internal const string GeneralTypesNamespace = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/";

    /// <summary>Namespace URI of OPC 40077 (EUROMAP 77).</summary>
    internal const string Imm2MesNamespace = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/";

    /// <summary>The DI DeviceSet object.</summary>
    // SDS-EMAP-22, SDS-EMAP-112 — DI DeviceSet object, parent of the IMM interfaces
    internal static readonly ExpandedNodeId DeviceSet = ExpandedNodeId.Parse("nsu=" + DiNamespace + ";i=5001");

    /// <summary>IMM_MES_InterfaceType.</summary>
    // SDS-EMAP-119 — Type an IMM interface is an instance of
    internal static readonly ExpandedNodeId ImmMesInterfaceType = ExpandedNodeId.Parse("nsu=" + Imm2MesNamespace + ";i=1007");

    /// <summary>MouldType of OPC 40083.</summary>
    // SDS-EMAP-122 — Placeholder type of the moulds
    internal static readonly ExpandedNodeId MouldType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1029");

    /// <summary>InjectionUnitType of OPC 40077.</summary>
    // SDS-EMAP-122 — Placeholder type of the injection units
    internal static readonly ExpandedNodeId InjectionUnitType = ExpandedNodeId.Parse("nsu=" + Imm2MesNamespace + ";i=1028");

    /// <summary>PowerUnitType of OPC 40083.</summary>
    // SDS-EMAP-122 — Placeholder type of the power units
    internal static readonly ExpandedNodeId PowerUnitType = ExpandedNodeId.Parse("nsu=" + GeneralTypesNamespace + ";i=1033");

    /// <summary>BrowseName of the MachineInformation object of an IMM interface.</summary>
    // SDS-EMAP-24 — MachineInformation object of an IMM interface
    internal static readonly (string? NamespaceUri, string Name) MachineInformation = (Imm2MesNamespace, "MachineInformation");

    /// <summary>BrowseNames of the MachineInformation properties declared by IMM_MES_InterfaceType.</summary>
    // SDS-EMAP-24 — MachineInformation properties of IMM_MES_InterfaceType
    internal static readonly (string? NamespaceUri, string Name)[] MachineInformationProperties =
    [
        (DiNamespace, "AssetId"),
        (DiNamespace, "ComponentName"),
        (GeneralTypesNamespace, "ControllerName"),
        (DiNamespace, "DeviceClass"),
        (DiNamespace, "DeviceManual"),
        (DiNamespace, "DeviceRevision"),
        (DiNamespace, "HardwareRevision"),
        (DiNamespace, "Manufacturer"),
        (DiNamespace, "ManufacturerUri"),
        (DiNamespace, "Model"),
        (DiNamespace, "ProductCode"),
        (DiNamespace, "ProductInstanceUri"),
        (DiNamespace, "RevisionCounter"),
        (DiNamespace, "SerialNumber"),
        (DiNamespace, "SoftwareRevision"),
        (GeneralTypesNamespace, "SupportedLogbookEvents")
    ];

    /// <summary>BrowseName of the Moulds container.</summary>
    // SDS-EMAP-122, SDS-EMAP-29 — Moulds container
    internal static readonly (string? NamespaceUri, string Name) Moulds = (Imm2MesNamespace, "Moulds");

    /// <summary>BrowseName of the InjectionUnits container.</summary>
    // SDS-EMAP-122, SDS-EMAP-29 — InjectionUnits container
    internal static readonly (string? NamespaceUri, string Name) InjectionUnits = (Imm2MesNamespace, "InjectionUnits");

    /// <summary>BrowseName of the PowerUnits container.</summary>
    // SDS-EMAP-122, SDS-EMAP-29 — PowerUnits container
    internal static readonly (string? NamespaceUri, string Name) PowerUnits = (Imm2MesNamespace, "PowerUnits");

    /// <summary>BrowseName of the IsPresent property of a mould (MouldType of OPC 40083).</summary>
    // SDS-EMAP-26 — IsPresent of a mould
    internal static readonly (string? NamespaceUri, string Name) MouldIsPresent = (GeneralTypesNamespace, "IsPresent");

    /// <summary>BrowseName of the IsPresent property of an injection unit (InjectionUnitType of OPC 40077).</summary>
    // SDS-EMAP-26 — IsPresent of an injection unit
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

    /// <summary>BrowseName of the NodeVersion property of a container (OPC 10000-3).</summary>
    // SDS-EMAP-29 — NodeVersion of a container
    internal static readonly QualifiedName NodeVersion = new(BrowseNames.NodeVersion);

    /// <summary>Profile URI of the OPC 40077 Basic Server Profile.</summary>
    // SDS-EMAP-27 — Facet string of Basic
    internal const string BasicFacet = "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Basic";

    /// <summary>Profile URI of the OPC 40077 Jobs Server Facet.</summary>
    // SDS-EMAP-27 — Facet string of Jobs
    internal const string JobsFacet = "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Jobs";

    /// <summary>Profile URI of the OPC 40077 ProductionDatasetManagement Server Facet.</summary>
    // SDS-EMAP-27 — Facet string of ProductionDatasetManagement
    internal const string ProductionDatasetManagementFacet = "http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/ProductionDatasetManagement";
}
