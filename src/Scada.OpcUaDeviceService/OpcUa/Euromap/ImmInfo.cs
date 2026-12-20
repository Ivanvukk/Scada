using Opc.Ua;

namespace Scada.OpcUaDeviceService.OpcUa.Euromap;

/// <summary>
/// One IMM interface found by discovery.
/// </summary>
/// <param name="NodeId">Node of the IMM interface in the current session.</param>
/// <param name="Name">BrowseName name of the IMM interface.</param>
/// <param name="MachineInformation">Converted value of each MachineInformation property the server provides, by BrowseName name.</param>
/// <param name="Moulds">BrowseName names of the present moulds.</param>
/// <param name="InjectionUnits">BrowseName names of the present injection units.</param>
/// <param name="PowerUnits">BrowseName names of the power units.</param>
/// <param name="TemperatureZones">Names of the temperature zones, each <c>&lt;unit BrowseName&gt;/&lt;zone BrowseName&gt;</c>.</param>
// SDS-EMAP-24, SDS-EMAP-122, SDS-EMAP-123 — Record of one discovered IMM interface
internal sealed record ImmInfo(
    NodeId NodeId,
    string Name,
    IReadOnlyDictionary<string, object?> MachineInformation,
    IReadOnlyList<string> Moulds,
    IReadOnlyList<string> InjectionUnits,
    IReadOnlyList<string> PowerUnits,
    IReadOnlyList<string> TemperatureZones)
{
    /// <summary>The containers of the IMM interface and their children.</summary>
    // SDS-EMAP-28 — Nodes a model change event may name
    internal IReadOnlySet<NodeId> ContainerNodes { get; init; } = new HashSet<NodeId>();

    /// <summary>The NodeVersion property of each container that has one.</summary>
    // SDS-EMAP-29 — NodeVersion nodes to monitor
    internal IReadOnlyList<NodeId> NodeVersions { get; init; } = [];
}

/// <summary>
/// The EUROMAP 77 facets the server lists in ServerProfileArray.
/// </summary>
/// <param name="Basic">Whether the server lists the Basic Server Profile.</param>
/// <param name="Jobs">Whether the server lists the Jobs Server Facet.</param>
/// <param name="ProductionDatasetManagement">Whether the server lists the ProductionDatasetManagement Server Facet.</param>
// SDS-EMAP-27, SDS-EMAP-32 — Facet flags, sent as three booleans
public sealed record FacetSet(bool Basic, bool Jobs, bool ProductionDatasetManagement);

/// <summary>
/// Result of one discovery: the facets of the server and its IMM interfaces.
/// </summary>
/// <param name="Facets">Facets of the server.</param>
/// <param name="ImmInterfaces">Every IMM interface found under the DeviceSet object.</param>
// SDS-EMAP-22, SDS-EMAP-27 — Result of one discovery
internal sealed record ImmDiscoveryResult(FacetSet Facets, IReadOnlyList<ImmInfo> ImmInterfaces);
