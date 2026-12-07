namespace Scada.Domain.Devices;

/// <summary>
/// Defines the kind of data source a device connects to.
/// Each device type is served by its own DeviceService.
/// </summary>
public enum DeviceType
{
    /// <summary>
    /// Simulated device - generates values internally (SimulatorDeviceService).
    /// </summary>
    Simulator,

    /// <summary>
    /// OPC UA server (OpcUaDeviceService).
    /// </summary>
    OpcUa,

    /// <summary>
    /// Modbus TCP device (ModbusDeviceService).
    /// </summary>
    Modbus
}
