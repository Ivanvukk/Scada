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
}

/// <summary>
/// The facets of the profile that the server lists in ServerProfileArray.
/// </summary>
/// <param name="Facets">Each facet of the profile whose URI the server lists.</param>
// SDS-CMP-35 — Facets of the profile the server lists
internal sealed record FacetSet(IReadOnlyList<ProfileFacet> Facets)
{
    /// <summary>
    /// Returns whether the server lists the facet with the given URI.
    /// </summary>
    /// <param name="uri">Profile URI of the facet.</param>
    /// <returns><c>true</c> when the set holds the facet.</returns>
    internal bool Contains(string uri)
    {
        foreach (var facet in Facets)
        {
            if (facet.Uri == uri)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Result of one discovery: the facets of the server and its Interfaces.
/// </summary>
/// <param name="Facets">Facets of the server.</param>
/// <param name="Interfaces">Every Interface found under the DeviceSet object.</param>
// SDS-CMP-28, SDS-CMP-35 — Result of one discovery
internal sealed record DiscoveryResult(FacetSet Facets, IReadOnlyList<InterfaceInfo> Interfaces);
