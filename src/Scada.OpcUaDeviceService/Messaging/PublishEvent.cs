namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes one event message of a device.
/// </summary>
/// <param name="message">The event message.</param>
/// <param name="cancellationToken">Cancellation token.</param>
// SDS-CMP-130 — Delegate that publishes an event message
internal delegate ValueTask PublishEvent(EventMessage message, CancellationToken cancellationToken);
