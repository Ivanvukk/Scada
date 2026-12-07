using Scada.Domain.Devices;
using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// Configuration of the device served by this service and the tags assigned to it.
/// </summary>
/// <param name="Device">Device with its protocol settings in <see cref="Device.Settings"/>.</param>
/// <param name="Tags">Tags that belong to the device.</param>
public sealed record DeviceConfiguration(Device Device, IReadOnlyList<Tag> Tags);
