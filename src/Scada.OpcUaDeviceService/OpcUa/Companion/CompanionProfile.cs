using Opc.Ua;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// The names a companion specification defines, used by the companion classes. Browse names are <c>(namespace URI, name)</c>.
/// </summary>
/// <param name="DeviceSet">The object whose children are the Interfaces.</param>
/// <param name="InterfaceType">Type of which an Interface is an instance or a subtype instance.</param>
/// <param name="Identification">Browse name of the identification object of an Interface.</param>
/// <param name="IdentificationProperties">Browse names of the identification properties.</param>
/// <param name="Containers">Placeholder containers of an Interface.</param>
/// <param name="Facets">Facets of the profile, each with the profile URI that the server lists in ServerProfileArray.</param>
/// <param name="VariableNamespaces">Namespace URIs whose variables below an Interface and its components discovery lists.</param>
/// <param name="EventTypes">Event types whose events, and those of their subtypes, are requested from each Interface.</param>
// SDS-CMP-03 — Names of one companion specification
internal sealed record CompanionProfile(
    ExpandedNodeId DeviceSet,
    ExpandedNodeId InterfaceType,
    (string? NamespaceUri, string Name) Identification,
    IReadOnlyList<(string? NamespaceUri, string Name)> IdentificationProperties,
    IReadOnlyList<PlaceholderContainer> Containers,
    // SDS-CMP-252 — Facets of the profile
    IReadOnlyList<ProfileFacet> Facets,
    // SDS-CMP-155 — Namespaces of the Variable list
    IReadOnlyList<string> VariableNamespaces,
    // SDS-CMP-59 — Event types of the profile
    IReadOnlyList<ExpandedNodeId> EventTypes);

/// <summary>
/// One placeholder container of an Interface.
/// </summary>
/// <param name="Name">Browse name of the container below the Interface.</param>
/// <param name="PlaceholderType">Type of which each placeholder instance is an instance or a subtype instance.</param>
/// <param name="IsPresent">Browse name of the IsPresent property of an instance, or <c>null</c> when the instances have none.</param>
/// <param name="Nested">Container below each present instance whose children are listed too, or <c>null</c>.</param>
// SDS-CMP-03, SDS-CMP-33, SDS-CMP-34 — Placeholder container of a profile
internal sealed record PlaceholderContainer(
    (string? NamespaceUri, string Name) Name,
    ExpandedNodeId PlaceholderType,
    (string? NamespaceUri, string Name)? IsPresent,
    NestedContainer? Nested);

/// <summary>
/// A container below each present placeholder instance.
/// </summary>
/// <param name="Name">Browse name of the container below the instance.</param>
/// <param name="Type">Type of which each listed child is an instance or a subtype instance.</param>
// SDS-CMP-03 — Container below a placeholder instance
internal sealed record NestedContainer((string? NamespaceUri, string Name) Name, ExpandedNodeId Type);

/// <summary>
/// One facet of a companion profile.
/// </summary>
/// <param name="Uri">Profile URI of the facet, as the server lists it in ServerProfileArray.</param>
/// <param name="ObjectName">Browse name of the object below an Interface that the facet owns, or <c>null</c> when it owns none.</param>
/// <param name="EventTypes">Event types that are requested only when the server lists the facet.</param>
// SDS-CMP-224 — Facet with its object and event types
internal sealed record ProfileFacet(string Uri, (string? NamespaceUri, string Name)? ObjectName, IReadOnlyList<ExpandedNodeId> EventTypes);
