using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scada.Domain.Devices;

/// <summary>
/// Reads and writes <see cref="Device.Settings"/> with the same JSON conventions
/// in every service: camelCase names, enums as strings.
/// </summary>
public static class DeviceSettingsSerializer
{
    /// <summary>
    /// JSON options used for device settings.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Reads the settings of a device.
    /// </summary>
    /// <typeparam name="TSettings">Settings type of the device's protocol.</typeparam>
    /// <param name="device">Device to read settings from.</param>
    /// <exception cref="InvalidOperationException">The settings are not valid JSON for <typeparamref name="TSettings"/>.</exception>
    public static TSettings Deserialize<TSettings>(Device device) where TSettings : new()
    {
        if (string.IsNullOrWhiteSpace(device.Settings))
        {
            return new TSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<TSettings>(device.Settings, Options) ?? new TSettings();
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Invalid settings for device '{device.Name}': {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Writes settings to a device.
    /// </summary>
    /// <typeparam name="TSettings">Settings type of the device's protocol.</typeparam>
    /// <param name="device">Device to write settings to.</param>
    /// <param name="settings">Settings to store.</param>
    public static void Serialize<TSettings>(Device device, TSettings settings)
    {
        device.Settings = JsonSerializer.Serialize(settings, Options);
    }
}
