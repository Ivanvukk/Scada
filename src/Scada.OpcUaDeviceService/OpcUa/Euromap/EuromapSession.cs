namespace Scada.OpcUaDeviceService.OpcUa.Euromap;

/// <summary>
/// EUROMAP 77 part of one OPC UA session. <see cref="OpcUaConnection"/> creates it only for a device
/// with interface profile <see cref="InterfaceProfile.Euromap77"/>, and it ends with the session.
/// </summary>
// SDS-EMAP-03 — Only starter of discovery and event items
internal sealed class EuromapSession;
