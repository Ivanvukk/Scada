namespace Scada.ManagementService.Persistence;

/// <summary>
/// The latest Machine description of one device, as reported by its device service.
/// </summary>
// SDS-MD-15 — One Machine description per device, keyed by DeviceId
internal sealed class MachineDescription
{
    /// <summary>Id of the device, the key.</summary>
    public Guid DeviceId { get; set; }

    /// <summary>UTC time at which the device service completed the discovery.</summary>
    public DateTime ReportTime { get; set; }

    /// <summary>The discovery result message body as received.</summary>
    public string Content { get; set; } = string.Empty;
}
