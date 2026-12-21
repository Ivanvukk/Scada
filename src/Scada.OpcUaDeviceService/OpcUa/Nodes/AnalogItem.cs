namespace Scada.OpcUaDeviceService.OpcUa.Nodes;

/// <summary>
/// EngineeringUnits and EURange that <see cref="NodeReader"/> read for the variable of one tag, each <c>null</c> when the server does not provide it.
/// </summary>
/// <param name="TagId">Id of the tag that monitors the variable.</param>
/// <param name="EngineeringUnits">Display name and unit id of the EngineeringUnits property.</param>
/// <param name="EuRange">Low and high limit of the EURange property.</param>
// SDS-OPC-375 — Internal analog item, mapped to the wire type on publish
internal sealed record AnalogItem(Guid TagId, (string DisplayName, int UnitId)? EngineeringUnits, (double Low, double High)? EuRange);
