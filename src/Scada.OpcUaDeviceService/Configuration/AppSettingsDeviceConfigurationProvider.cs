using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// Reads device and tag configuration from appsettings ("Device" and "Tags" sections).
/// Registered only in Development, everywhere else <see cref="ManagementServiceConfigurationProvider"/> is used.
/// </summary>
/// <remarks>
/// "Device:Settings" is written as a JSON object in appsettings for readability and
/// converted to the JSON string that ManagementService will deliver.
/// </remarks>
public sealed class AppSettingsDeviceConfigurationProvider(IConfiguration configuration) : IDeviceConfigurationProvider
{
    /// <inheritdoc />
    public Task<DeviceConfiguration> GetConfigurationAsync(CancellationToken cancellationToken)
    {
        var section = configuration.GetSection("Device");
        var device = section.Get<Device>()
            ?? throw new InvalidOperationException("Missing 'Device' configuration section.");

        var settings = section.GetSection("Settings").Get<OpcUaSettings>() ?? new OpcUaSettings();
        DeviceSettingsSerializer.Serialize(device, settings);

        var tags = configuration.GetSection("Tags").Get<List<Tag>>() ?? [];
        foreach (var tag in tags)
        {
            tag.DeviceId = device.Id;
        }

        return Task.FromResult(new DeviceConfiguration(device, tags));
    }
}
