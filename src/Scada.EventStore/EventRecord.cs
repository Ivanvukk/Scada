namespace Scada.EventStore;

/// <summary>
/// One row of table <c>events</c>, without the database-assigned <c>sequence</c> and <c>recorded_time</c>.
/// </summary>
/// <param name="DeviceId">Device that reported the event.</param>
/// <param name="Kind">Device event or system event.</param>
/// <param name="EventId">OPC UA EventId as base64, or a GUID for a system event.</param>
/// <param name="EventType">NodeId of the event type in <c>nsu=</c> form.</param>
/// <param name="EventTypeName">BrowseName of the event type.</param>
/// <param name="DeviceTime">Time the device gave the event.</param>
/// <param name="Severity">Severity, 1 to 1000.</param>
/// <param name="Message">Message, or null when the device sends none.</param>
/// <param name="SourceName">Source name, or null when the device sends none.</param>
/// <param name="ConditionId">Condition id, set only for a condition.</param>
/// <param name="IsAlarm">Whether the record holds an alarm change.</param>
/// <param name="Fields">JSON object text of the event-type-specific fields, or null when there are none.</param>
// SDS-EVT-24, SDS-EVT-45, SDS-EVT-61 — Event record with ADR-0004 columns, alarm flag, fields
public sealed record EventRecord(
    Guid DeviceId,
    EventKind Kind,
    string EventId,
    string EventType,
    string EventTypeName,
    DateTimeOffset DeviceTime,
    short Severity,
    string? Message,
    string? SourceName,
    string? ConditionId,
    bool IsAlarm,
    string? Fields = null);
