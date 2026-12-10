using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// A ready-to-publish value change on its way from the notification callback to the value reader.
/// </summary>
/// <param name="Message">Value-changed message to publish.</param>
/// <param name="ReceivedAt">UTC time at which the notification of the value was received.</param>
// SDS-OPC-99, SDS-OPC-182 — Value channel item with notification receive time
public sealed record QueuedTagValue(TagValueChanged Message, DateTime ReceivedAt);
