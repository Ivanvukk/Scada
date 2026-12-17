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
}
