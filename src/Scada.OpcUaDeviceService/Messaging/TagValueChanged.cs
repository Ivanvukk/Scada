using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// "Value changed" message sent by DeviceServices to TagService, HistorianService and AlarmService.
/// </summary>
/// <param name="TagId">Id of the tag whose value changed.</param>
/// <param name="Value">New value.</param>
/// <param name="Quality">Quality of the new value.</param>
/// <param name="Timestamp">Source timestamp of the value (UTC).</param>
public sealed record TagValueChanged(Guid TagId, object? Value, Quality Quality, DateTime Timestamp);
