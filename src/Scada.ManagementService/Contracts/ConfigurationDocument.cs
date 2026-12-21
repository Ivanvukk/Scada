namespace Scada.ManagementService.Contracts;

/// <summary>
/// Configuration document of one device: the device and every tag that references it.
/// </summary>
/// <param name="Device">The device configuration.</param>
/// <param name="Tags">The tag configurations whose device reference is the device.</param>
// SDS-CFG-51, SDS-CFG-53 — Document { device, tags } built from DeviceDto and TagDto
internal sealed record ConfigurationDocument(DeviceDto Device, IReadOnlyList<TagDto> Tags);
