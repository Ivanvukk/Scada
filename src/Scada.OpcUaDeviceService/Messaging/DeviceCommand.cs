namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Runtime command for the device worker, written by <see cref="ManagementMessageConsumer"/>.
/// </summary>
// SDS-OPC-30 — Command read by OpcUaDeviceWorker
public enum DeviceCommand
{
    /// <summary>
    /// The device configuration changed.
    /// </summary>
    DeviceConfig,

    /// <summary>
    /// The tag configuration changed.
    /// </summary>
    TagConfig,

    /// <summary>
    /// ManagementService requests the device to start.
    /// </summary>
    Start,

    /// <summary>
    /// ManagementService requests the device to stop.
    /// </summary>
    Stop
}
