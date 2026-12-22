using System.Text;
using Opc.Ua;

namespace Scada.OpcUaDeviceService.OpcUa.Nodes;

/// <summary>
/// Parses the tag addresses that name a namespace by its URI instead of by its session-specific index,
/// and the browse path addresses relative to an IMM interface.
/// </summary>
internal static class TagAddressResolver
{
    /// <summary>
    /// Prefix of a tag address that names its namespace by URI.
    /// </summary>
    internal const string NamespaceUriPrefix = "nsu=";

    /// <summary>
    /// Prefix of a browse path address.
    /// </summary>
    internal const string BrowsePathPrefix = "imm=";

    /// <summary>
    /// Reports whether a tag address names its namespace by URI.
    /// </summary>
    /// <param name="address">Configured tag address.</param>
    /// <returns><c>true</c> when the address starts with <c>nsu=</c>.</returns>
    // SDS-CMP-13 — Address starting with nsu=
    public static bool IsNamespaceUriAddress(string address) => address.StartsWith(NamespaceUriPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Parses a tag address that names its namespace by URI.
    /// </summary>
    /// <param name="address">Tag address starting with <c>nsu=</c>.</param>
    /// <returns>The parsed address with its namespace URI.</returns>
    /// <exception cref="ServiceResultException">The address is not a valid expanded node id.</exception>
    // SDS-CMP-13 — Parse with ExpandedNodeId.Parse
    public static ExpandedNodeId ParseNamespaceUriAddress(string address) => ExpandedNodeId.Parse(address);

    /// <summary>
    /// Resolves a tag address to a node id, converting an <c>nsu=</c> address with the given namespace table.
    /// </summary>
    /// <param name="address">Configured tag address.</param>
    /// <param name="namespaceUris">Namespace table of the current session.</param>
    /// <returns>The node id, or <see cref="NodeId.Null"/> when the namespace URI is not in the namespace table.</returns>
    /// <exception cref="ServiceResultException">The address cannot be parsed.</exception>
    // SDS-OPC-72, SDS-CMP-109 — One resolver, its NodeId kept for writing
    public static NodeId Resolve(string address, NamespaceTable namespaceUris)
    {
        if (!IsNamespaceUriAddress(address))
        {
            return NodeId.Parse(address);
        }

        var parsed = ParseNamespaceUriAddress(address);
        // SDS-CMP-14 — Namespace URI to the index of the current session
        return ExpandedNodeId.ToNodeId(parsed, namespaceUris);
    }

    /// <summary>
    /// Reports whether a tag address is a browse path relative to an IMM interface.
    /// </summary>
    /// <param name="address">Configured tag address.</param>
    /// <returns><c>true</c> when the address starts with <c>imm=</c>.</returns>
    // SDS-CMP-23 — Address starting with imm=
    public static bool IsBrowsePathAddress(string address) => address.StartsWith(BrowsePathPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Parses a browse path address <c>imm=&lt;IMM name&gt;/&lt;namespace URI&gt;#&lt;BrowseName&gt;/…</c> into its IMM name and elements.
    /// </summary>
    /// <param name="address">Tag address starting with <c>imm=</c>.</param>
    /// <returns>The IMM name and the elements, each with its namespace URI, or <c>null</c> for a plain name.</returns>
    /// <exception cref="FormatException">The IMM name or an element is empty, or a URI element has no <c>#</c>.</exception>
    // SDS-CMP-23 — Split into IMM name and elements
    public static (string ImmName, IReadOnlyList<(string? NamespaceUri, string Name)> Elements) ParseBrowsePathAddress(string address)
    {
        var path = address.AsSpan(BrowsePathPrefix.Length);
        var slash = path.IndexOf('/');
        if (slash <= 0)
        {
            throw new FormatException($"Browse path address {address} has no IMM name or no element.");
        }

        var immName = path[..slash].ToString();
        var elements = new List<(string? NamespaceUri, string Name)>();
        var rest = path[(slash + 1)..];
        while (true)
        {
            string? namespaceUri = null;
            var nameStart = 0;
            if (StartsWithUriScheme(rest))
            {
                var hash = rest.IndexOf('#');
                if (hash < 0)
                {
                    throw new FormatException($"Browse path address {address} has a namespace URI without '#'.");
                }

                namespaceUri = rest[..hash].ToString();
                nameStart = hash + 1;
            }

            var end = rest[nameStart..].IndexOf('/');
            var name = end < 0 ? rest[nameStart..] : rest.Slice(nameStart, end);
            if (name.IsEmpty)
            {
                throw new FormatException($"Browse path address {address} has an empty element.");
            }

            elements.Add((namespaceUri, name.ToString()));
            if (end < 0)
            {
                return (immName, elements);
            }

            rest = rest[(nameStart + end + 1)..];
        }
    }

    /// <summary>
    /// Builds a browse path address <c>imm=&lt;Interface name&gt;/&lt;namespace URI&gt;#&lt;BrowseName&gt;/…</c> that
    /// <see cref="ParseBrowsePathAddress"/> reads back.
    /// </summary>
    /// <param name="interfaceName">BrowseName name of the Interface.</param>
    /// <param name="elements">Elements below the Interface, each with its namespace URI.</param>
    /// <returns>The browse path address.</returns>
    // SDS-CMP-161 — Address with the namespace URI on every element
    public static string BuildAddress(string interfaceName, IReadOnlyList<(string NamespaceUri, string Name)> elements)
    {
        var address = new StringBuilder(BrowsePathPrefix).Append(interfaceName);
        foreach (var (namespaceUri, name) in elements)
        {
            address.Append('/').Append(namespaceUri).Append('#').Append(name);
        }

        return address.ToString();
    }

    // SDS-CMP-23 — Element starts with a URI scheme and ':'
    private static bool StartsWithUriScheme(ReadOnlySpan<char> element)
    {
        if (element.IsEmpty || !char.IsAsciiLetter(element[0]))
        {
            return false;
        }

        for (var i = 1; i < element.Length; i++)
        {
            var c = element[i];
            if (c == ':')
            {
                return true;
            }

            if (!char.IsAsciiLetterOrDigit(c) && c != '+' && c != '.' && c != '-')
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Builds the relative path of browse path elements over hierarchical references, including subtypes.
    /// </summary>
    /// <param name="elements">Elements of the parsed browse path address.</param>
    /// <param name="namespaceUris">Namespace table of the current session.</param>
    /// <param name="immNamespaceIndex">Namespace index of the BrowseName of the IMM interface.</param>
    /// <returns>The relative path, or <c>null</c> when a namespace URI is not in the namespace table.</returns>
    // SDS-CMP-23, SDS-CMP-24 — Elements to RelativePath with inherited namespaces
    public static RelativePath? BuildRelativePath(IReadOnlyList<(string? NamespaceUri, string Name)> elements, NamespaceTable namespaceUris,
        ushort immNamespaceIndex)
    {
        var pathElements = new RelativePathElement[elements.Count];
        var namespaceIndex = immNamespaceIndex;
        for (var i = 0; i < elements.Count; i++)
        {
            var (namespaceUri, name) = elements[i];
            if (namespaceUri is not null)
            {
                var index = namespaceUris.GetIndex(namespaceUri);
                if (index < 0)
                {
                    return null;
                }

                namespaceIndex = (ushort)index;
            }

            pathElements[i] = new RelativePathElement
            {
                ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
                IsInverse = false,
                IncludeSubtypes = true,
                TargetName = new QualifiedName(name, namespaceIndex)
            };
        }

        return new RelativePath { Elements = pathElements };
    }
}
