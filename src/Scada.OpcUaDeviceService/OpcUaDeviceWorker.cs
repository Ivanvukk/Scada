using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService;

/// <summary>
/// Runs the device: loads configuration, connects to the OPC UA server and
/// retries after a delay when connecting fails.
/// </summary>
public sealed class OpcUaDeviceWorker(
    IDeviceConfigurationProvider configurationProvider,
    OpcUaUserIdentityFactory identityFactory,
    IServiceProvider serviceProvider,
    ILogger<OpcUaDeviceWorker> logger) : BackgroundService
{
    /// <summary>
    /// Current device state.
    /// </summary>
    public DeviceState State { get; private set; } = DeviceState.Stopped;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var configuration = await configurationProvider.GetConfigurationAsync(stoppingToken);
            var device = configuration.Device;

            if (!device.IsEnabled)
            {
                logger.LogInformation("Device {DeviceName} is disabled", device.Name);
                await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
                return;
            }

            if (device.DeviceType != DeviceType.OpcUa)
            {
                throw new InvalidOperationException(
                    $"Device '{device.Name}' is of type {device.DeviceType}; this service runs only OpcUa devices.");
            }

            var settings = DeviceSettingsSerializer.Deserialize<OpcUaSettings>(device);
            var errors = settings.Validate();
            if (errors.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Invalid OPC UA settings for device '{device.Name}': {string.Join(" ", errors)}");
            }

            var tags = configuration.Tags
                .Where(t => t.IsEnabled && t.TagType is TagType.Input or TagType.Output)
                .ToList();

            await using var connection = ActivatorUtilities.CreateInstance<OpcUaConnection>(serviceProvider);
            connection.StateChanged += SetState;

            try
            {
                var identity = await identityFactory.CreateAsync(device, stoppingToken);
                await connection.ConnectAsync(device, settings, identity, tags, stoppingToken);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                SetState(DeviceState.Faulted);
                logger.LogError(ex, "Device {DeviceName} failed, retrying in {Delay} ms", device.Name, device.ReconnectPeriod);
                await Task.Delay(device.ReconnectPeriod, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
            }
        }
    }

    private void SetState(DeviceState state)
    {
        if (State == state)
        {
            return;
        }

        logger.LogInformation("Device state {Previous} -> {New}", State, state);
        State = state;
    }
}
