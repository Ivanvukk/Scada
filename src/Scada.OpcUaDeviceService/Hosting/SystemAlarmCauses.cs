namespace Scada.OpcUaDeviceService.Hosting;

/// <summary>
/// Cause keys of the System alarms of the device: the alarm identity and the event type of their event records.
/// </summary>
// SDS-OPC-384 — Cause keys of the System alarms
public static class SystemAlarmCauses
{
    /// <summary>Cause of the System alarm while the device is Misconfigured.</summary>
    public const string ConfigurationError = "scada:ConfigurationError";

    /// <summary>Cause of the System alarm while device state messages are marked configuration outdated.</summary>
    public const string ConfigurationNotApplied = "scada:ConfigurationNotApplied";
}
