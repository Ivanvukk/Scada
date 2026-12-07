namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// Provides the device and tag configuration for this service.
/// </summary>
public interface IDeviceConfigurationProvider
{
    /// <summary>
    /// Loads the current device configuration.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Device configuration with its enabled tags.</returns>
    Task<DeviceConfiguration> GetConfigurationAsync(CancellationToken cancellationToken);
}
