using Scada.EventStore;
using Scada.OpcUaDeviceService.OpcUa.Companion;

namespace Scada.OpcUaDeviceService.Hosting;

/// <summary>
/// Writes the alarm change records of the System alarms of the device, and their event records, through the queues.
/// </summary>
/// <param name="alarmQueue">Alarm queue of the device.</param>
/// <param name="eventQueue">Event queue of the device.</param>
/// <param name="timeProvider">Clock of the device time.</param>
// SDS-OPC-383 — Writes System alarms only through the queues
public sealed class SystemAlarmWriter(AlarmQueue alarmQueue, EventQueue eventQueue, TimeProvider timeProvider)
{
    // SDS-OPC-388 — Severity of every System alarm record
    internal const short Severity = 700;

    /// <summary>
    /// Writes one alarm change record and one event record of a System alarm.
    /// </summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="deviceName">Name of the device.</param>
    /// <param name="cause">Cause key from <see cref="SystemAlarmCauses"/>.</param>
    /// <param name="active">Whether the alarm became active.</param>
    // SDS-OPC-385, SDS-OPC-386 — One alarm record and one event record
    internal void WriteChange(Guid deviceId, string deviceName, string cause, bool active)
    {
        alarmQueue.Enqueue(CreateAlarmRecord(deviceId, deviceName, cause, active));
        // SDS-OPC-386, SDS-OPC-387, SDS-OPC-396 — System alarm event record named by the cause key
        eventQueue.Enqueue(new EventRecord(deviceId, EventKind.System, Guid.NewGuid().ToString(), cause, cause,
            timeProvider.GetUtcNow(), Severity, Message(cause, deviceName), null, null, IsAlarm: true));
    }

    /// <summary>
    /// Writes the current state of each System alarm of the device as an alarm change record, without event records.
    /// </summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="deviceName">Name of the device.</param>
    /// <param name="misconfigured">Whether the device is Misconfigured.</param>
    /// <param name="outdated">Whether device state messages are marked configuration outdated.</param>
    // SDS-OPC-393 — One alarm record per cause at start
    internal void WriteStart(Guid deviceId, string deviceName, bool misconfigured, bool outdated)
    {
        alarmQueue.Enqueue(CreateAlarmRecord(deviceId, deviceName, SystemAlarmCauses.ConfigurationError, misconfigured));
        alarmQueue.Enqueue(CreateAlarmRecord(deviceId, deviceName, SystemAlarmCauses.ConfigurationNotApplied, outdated));
    }

    // SDS-OPC-385, SDS-OPC-387 — System alarm record with the cause key as identity
    private AlarmRecord CreateAlarmRecord(Guid deviceId, string deviceName, string cause, bool active)
        => new(deviceId, EventKind.System, Guid.NewGuid().ToString(), cause, cause, timeProvider.GetUtcNow(), Severity,
            Message(cause, deviceName), null, cause, active);

    // SDS-OPC-388 — Message text per cause
    private static string Message(string cause, string deviceName) => cause switch
    {
        SystemAlarmCauses.ConfigurationError => $"Configuration error of device {deviceName}",
        SystemAlarmCauses.ConfigurationNotApplied => $"Configuration change not applied on device {deviceName}",
        _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, "Unknown System alarm cause.")
    };
}
