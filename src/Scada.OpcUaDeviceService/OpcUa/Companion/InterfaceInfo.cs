using Opc.Ua;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// One Interface found by discovery.
/// </summary>
/// <param name="NodeId">Node of the Interface in the current session.</param>
/// <param name="Name">BrowseName name of the Interface.</param>
/// <param name="Identification">Converted value of each identification property the server provides, by BrowseName name.</param>
/// <param name="Placeholders">BrowseName names of the present placeholder instances, by the BrowseName name of their container.</param>
/// <param name="NestedPlaceholders">Names of the nested container children, each <c>&lt;instance BrowseName&gt;/&lt;child BrowseName&gt;</c>,
/// by the BrowseName name of the placeholder container.</param>
// SDS-CMP-30, SDS-CMP-33, SDS-EMAP-123 — Record of one discovered Interface
internal sealed record InterfaceInfo(
    NodeId NodeId,
    string Name,
    IReadOnlyDictionary<string, object?> Identification,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Placeholders,
    IReadOnlyDictionary<string, IReadOnlyList<string>> NestedPlaceholders)
{
    /// <summary>The containers of the Interface and their children.</summary>
    // SDS-CMP-36 — Nodes a model change event may name
    internal IReadOnlySet<NodeId> ContainerNodes { get; init; } = new HashSet<NodeId>();

    /// <summary>The NodeVersion property of each container that has one.</summary>
    // SDS-CMP-37 — NodeVersion nodes to monitor
    internal IReadOnlyList<NodeId> NodeVersions { get; init; } = [];

    /// <summary>The variables of the Variable list that the server provides below the Interface and its components.</summary>
    // SDS-CMP-159 — Variables filled by ReadInterfaceAsync
    internal IReadOnlyList<VariableInfo> Variables { get; init; } = [];
}

/// <summary>
/// One variable of the Variable list found by discovery.
/// </summary>
/// <param name="Component">Interface name, instance BrowseName, or <c>&lt;instance&gt;/&lt;nested&gt;</c>.</param>
/// <param name="Name">Browse path of the variable below its component, with <c>/</c> between BrowseNames.</param>
/// <param name="Address">Browse path tag address of the variable.</param>
/// <param name="DataType">Built-in type name, <c>Enumeration</c>, <c>Structure</c>, or <c>Array</c>.</param>
// SDS-CMP-159, SDS-CMP-160, SDS-CMP-166 — Record of one listed variable
internal sealed record VariableInfo(string Component, string Name, string Address, string DataType);

/// <summary>
/// Result of one discovery: the facets of the server and its Interfaces.
/// </summary>
/// <param name="Facets">Facet set: the facet URIs of the profile that the server lists in ServerProfileArray.</param>
/// <param name="Interfaces">Every Interface found under the DeviceSet object.</param>
// SDS-CMP-28, SDS-CMP-35 — Result of one discovery
internal sealed record DiscoveryResult(IReadOnlySet<string> Facets, IReadOnlyList<InterfaceInfo> Interfaces);
