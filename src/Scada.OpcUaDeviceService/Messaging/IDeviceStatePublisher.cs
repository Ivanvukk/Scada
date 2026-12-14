using Scada.Domain.Devices;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes the device state to other services: on every change and as a heartbeat.
/// </summary>
// SDS-OPC-131 — Service-owned device state publishing boundary
public interface IDeviceStatePublisher
{
    /// <summary>
    /// Reports a device state change. Never blocks and never throws, so it is safe on SDK threads.
    /// </summary>
    /// <param name="state">The new device state.</param>
    void Report(DeviceState state);

    /// <summary>
    /// Reports whether the device runs on an older configuration after a failed reload.
    /// Carried by every later state change and heartbeat. Never blocks and never throws.
    /// </summary>
    /// <param name="outdated"><c>true</c> after a failed reload, <c>false</c> after the next successful load.</param>
    // SDS-OPC-244, SDS-OPC-298 — Configuration outdated flag for the state messages
    void ReportConfigurationOutdated(bool outdated);
}
