namespace Scada.EventStore;

/// <summary>
/// One row of table <c>alarm_events</c>, without the database-assigned <c>sequence</c>, <c>recorded_time</c>, and <c>tx_id</c>.
/// </summary>
/// <param name="DeviceId">Device that reported the alarm change.</param>
/// <param name="Kind">Device alarm or system alarm.</param>
/// <param name="EventId">Change id: the OPC UA EventId as base64, or a GUID for a system alarm.</param>
/// <param name="EventType">NodeId of the event type in <c>nsu=</c> form.</param>
/// <param name="EventTypeName">BrowseName of the event type.</param>
/// <param name="DeviceTime">Time the device gave the alarm change, in UTC.</param>
/// <param name="Severity">Severity, 1 to 1000.</param>
/// <param name="Message">Message, or null when the device sends none.</param>
/// <param name="SourceName">Source name, or null when the device sends none.</param>
/// <param name="ConditionId">Alarm identity: the Condition NodeId of a device alarm, or a fixed cause key of a system alarm.</param>
/// <param name="Active">Whether the alarm became active (true) or inactive (false).</param>
// SDS-ALM-41, SDS-ALM-42 — Alarm record: event properties plus Active
public sealed record AlarmRecord(
    Guid DeviceId,
    EventKind Kind,
    string EventId,
    string EventType,
    string EventTypeName,
    DateTimeOffset DeviceTime,
    short Severity,
    string? Message,
    string? SourceName,
    string ConditionId,
    bool Active);
