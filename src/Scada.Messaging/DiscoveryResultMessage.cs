namespace Scada.Messaging;

/// <summary>
/// Discovery result message, sent after each completed discovery with the complete result for the device (ADR-0002 amendment 11).
/// The body is the same for every companion profile.
/// </summary>
/// <param name="DeviceId">Id of the served device.</param>
/// <param name="Timestamp">UTC time at which the discovery completed.</param>
/// <param name="Profile">Interface profile of the device, written as its integer value.</param>
/// <param name="Facets">Facet profile URIs of the companion profile that the server lists in ServerProfileArray.</param>
/// <param name="Interfaces">Every Interface found.</param>
/// <param name="AnalogItems">Every active tag whose node is an analog item.</param>
// SDS-CMP-120, SDS-CMP-121, SDS-MD-30 — Body deviceId, timestamp, profile, facets, interfaces, analogItems
public sealed record DiscoveryResultMessage(
    Guid DeviceId,
    DateTime Timestamp,
    InterfaceProfile Profile,
    IReadOnlyList<string> Facets,
    IReadOnlyList<DiscoveredInterface> Interfaces,
    IReadOnlyList<DiscoveredAnalogItem> AnalogItems);

/// <summary>
/// One Interface in a <see cref="DiscoveryResultMessage"/>.
/// </summary>
/// <param name="Name">BrowseName of the Interface.</param>
/// <param name="Identification">One member per identification property the server provides, named by its BrowseName in camelCase.</param>
/// <param name="Placeholders">BrowseNames of the present placeholder instances, keyed by container BrowseName as written.</param>
/// <param name="NestedPlaceholders">Nested instances as <c>&lt;instance&gt;/&lt;nested&gt;</c>, keyed by container BrowseName as written.</param>
// SDS-CMP-122, SDS-MD-30 — Interface with placeholders keyed by container BrowseName
public sealed record DiscoveredInterface(
    string Name,
    IReadOnlyDictionary<string, object?> Identification,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Placeholders,
    IReadOnlyDictionary<string, IReadOnlyList<string>> NestedPlaceholders)
{
    /// <summary>The variables of the Variable list that the server provides (ADR-0002 amendment 14).</summary>
    // SDS-CMP-162 — Variables of the Interface on the wire
    public IReadOnlyList<DiscoveredVariable> Variables { get; init; } = [];
}

/// <summary>
/// One variable in a <see cref="DiscoveredInterface"/>.
/// </summary>
/// <param name="Component">Interface name, instance name, or <c>&lt;instance&gt;/&lt;nested&gt;</c>.</param>
/// <param name="Name">Browse path below the component, <c>/</c>-separated.</param>
/// <param name="Address">Ready tag address of the variable.</param>
/// <param name="DataType">OPC UA built-in type name, <c>Enumeration</c>, <c>Structure</c>, or <c>Array</c>.</param>
// SDS-CMP-162 — Variable component, name, address, dataType
public sealed record DiscoveredVariable(string Component, string Name, string Address, string DataType);

/// <summary>
/// One analog item in a <see cref="DiscoveryResultMessage"/>.
/// </summary>
/// <param name="TagId">Id of the tag.</param>
/// <param name="EngineeringUnits">EngineeringUnits of the node, or <c>null</c> when the server does not provide it.</param>
/// <param name="EuRange">EURange of the node, or <c>null</c> when the server does not provide it.</param>
// SDS-CMP-123, SDS-MD-30 — Analog item tagId, engineeringUnits, euRange
public sealed record DiscoveredAnalogItem(Guid TagId, DiscoveredEngineeringUnits? EngineeringUnits, DiscoveredRange? EuRange);

/// <summary>
/// EngineeringUnits of an analog item.
/// </summary>
/// <param name="DisplayName">Display name of the unit.</param>
/// <param name="UnitId">Unit id of the unit.</param>
// SDS-CMP-123, SDS-MD-30 — Engineering units displayName, unitId
public sealed record DiscoveredEngineeringUnits(string DisplayName, int UnitId);

/// <summary>
/// EURange of an analog item.
/// </summary>
/// <param name="Low">Low limit.</param>
/// <param name="High">High limit.</param>
// SDS-CMP-123, SDS-MD-30 — Range low, high
public sealed record DiscoveredRange(double Low, double High);
