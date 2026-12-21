using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Nodes;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes one completed discovery result of a device with the analog items of its active tags.
/// </summary>
/// <param name="deviceId">Id of the served device.</param>
/// <param name="profile">Interface profile of the device.</param>
/// <param name="result">The completed discovery result.</param>
/// <param name="analogItems">Analog items of the active tags of the session.</param>
/// <param name="cancellationToken">Cancellation token.</param>
// SDS-OPC-376 — Delegate that publishes a discovery result
internal delegate ValueTask PublishDiscoveryResult(Guid deviceId, InterfaceProfile profile, DiscoveryResult result,
    IReadOnlyList<AnalogItem> analogItems, CancellationToken cancellationToken);
