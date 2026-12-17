namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// The config key of the served device id and the one place that reads it.
/// </summary>
// SDS-OPC-351 — Device id key and reader
internal static class DeviceIdConfiguration
{
    /// <summary>
    /// Config key of the served device id.
    /// </summary>
    // SDS-OPC-03 — Device id from Device:Id, set by Device__Id
    internal const string Key = "Device:Id";

    /// <summary>
    /// Reads the served device id.
    /// </summary>
    /// <param name="configuration">Configuration holding <see cref="Key"/>.</param>
    /// <param name="deviceId">The device id, or <see cref="Guid.Empty"/> when the key holds none.</param>
    /// <returns><c>true</c> if the key holds a device id.</returns>
    // SDS-OPC-351 — Parse Device:Id as a Guid
    internal static bool TryRead(IConfiguration configuration, out Guid deviceId)
        => Guid.TryParse(configuration[Key], out deviceId);
}
