namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Defines the interface profile of a device: the companion specification whose behaviour the service applies.
/// </summary>
// SDS-EMAP-01 — Interface profile values None and Euromap77
public enum InterfaceProfile
{
    /// <summary>
    /// No companion specification, only the general OPC UA behaviour.
    /// </summary>
    None,

    /// <summary>
    /// EUROMAP 77 (OPC 40077), the interface between an injection moulding machine and an MES.
    /// </summary>
    Euromap77
}
