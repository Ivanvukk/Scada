using Opc.Ua;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Parses the tag addresses that name a namespace by its URI instead of by its session-specific index.
/// </summary>
internal static class TagAddressResolver
{
    /// <summary>
    /// Prefix of a tag address that names its namespace by URI.
    /// </summary>
    internal const string NamespaceUriPrefix = "nsu=";

    /// <summary>
    /// Reports whether a tag address names its namespace by URI.
    /// </summary>
    /// <param name="address">Configured tag address.</param>
    /// <returns><c>true</c> when the address starts with <c>nsu=</c>.</returns>
    // SDS-EMAP-13 — Address starting with nsu=
    public static bool IsNamespaceUriAddress(string address) => address.StartsWith(NamespaceUriPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Parses a tag address that names its namespace by URI.
    /// </summary>
    /// <param name="address">Tag address starting with <c>nsu=</c>.</param>
    /// <returns>The parsed address with its namespace URI.</returns>
    /// <exception cref="ServiceResultException">The address is not a valid expanded node id.</exception>
    // SDS-EMAP-13 — Parse with ExpandedNodeId.Parse
    public static ExpandedNodeId ParseNamespaceUriAddress(string address) => ExpandedNodeId.Parse(address);

    /// <summary>
    /// Resolves a tag address to a node id, converting an <c>nsu=</c> address with the given namespace table.
    /// </summary>
    /// <param name="address">Configured tag address.</param>
    /// <param name="namespaceUris">Namespace table of the current session.</param>
    /// <returns>The node id, or <see cref="NodeId.Null"/> when the namespace URI is not in the namespace table.</returns>
    /// <exception cref="ServiceResultException">The address cannot be parsed.</exception>
    // SDS-OPC-72, SDS-OPC-352, SDS-EMAP-105 — One resolver for monitoring and writing
    public static NodeId Resolve(string address, NamespaceTable namespaceUris)
    {
        if (!IsNamespaceUriAddress(address))
        {
            return NodeId.Parse(address);
        }

        var parsed = ParseNamespaceUriAddress(address);
        // SDS-EMAP-14 — Namespace URI to the index of the current session
        return ExpandedNodeId.ToNodeId(parsed, namespaceUris);
    }
}
