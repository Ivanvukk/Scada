using Scada.EventStore;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Hands one alarm change record of the device to its alarm queue.
/// </summary>
/// <param name="record">The alarm change record.</param>
/// <param name="cancellationToken">Cancellation token.</param>
// SDS-CMP-201 — Delegate that takes a mapped alarm change record
internal delegate ValueTask PublishAlarm(AlarmRecord record, CancellationToken cancellationToken);
