using Scada.EventStore;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Hands one event record of the device to its event queue.
/// </summary>
/// <param name="record">The event record.</param>
/// <param name="cancellationToken">Cancellation token.</param>
// SDS-CMP-137 — Delegate that takes a mapped event record
internal delegate ValueTask PublishEvent(EventRecord record, CancellationToken cancellationToken);
