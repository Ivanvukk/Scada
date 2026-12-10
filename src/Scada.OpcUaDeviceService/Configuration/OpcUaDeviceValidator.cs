using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// Validates the device fields and the OPC UA settings of a device configuration.
/// </summary>
public static class OpcUaDeviceValidator
{
    /// <summary>
    /// Returns every validation error of the device and its OPC UA settings.
    /// </summary>
    /// <param name="device">Device to validate.</param>
    /// <param name="settings">The deserialized settings, or <c>null</c> when they cannot be read.</param>
    /// <returns>Validation errors; empty when the configuration is valid.</returns>
    // SDS-OPC-13, SDS-OPC-256 — Device and settings errors in one list, none per tag
    public static IReadOnlyList<string> Validate(Device device, out OpcUaSettings? settings)
    {
        var errors = new List<string>();

        // SDS-OPC-11 — Reconnect period must be > 0
        if (device.ReconnectPeriod <= 0)
        {
            errors.Add("ReconnectPeriod must be greater than 0.");
        }

        // SDS-OPC-12, SDS-OPC-178 — Only defined values, UserName with None stays valid
        if (!Enum.IsDefined(device.Authentication))
        {
            errors.Add($"Authentication '{device.Authentication}' is not a defined authentication mode.");
        }

        // SDS-OPC-10 — Unreadable settings become a validation error
        try
        {
            settings = DeviceSettingsSerializer.Deserialize<OpcUaSettings>(device);
        }
        catch (InvalidOperationException ex)
        {
            settings = null;
            errors.Add(ex.Message);
            return errors;
        }

        errors.AddRange(settings.Validate());
        return errors;
    }
}
