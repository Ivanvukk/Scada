using System.Text.Json.Nodes;
using Scada.Domain.Devices;
using Scada.Domain.Tags;

namespace Scada.ManagementService.Contracts;

/// <summary>
/// Converts between the domain entities and the configuration interface. Runtime fields never cross it.
/// </summary>
// SDS-CFG-05 — Converts between Device, Tag, and their DTOs
internal static class ConfigurationMapper
{
    /// <summary>The configuration of <paramref name="device"/> with its identifier.</summary>
    public static DeviceDto ToDto(Device device) =>
        new(
            device.Id,
            device.Name,
            device.Description,
            device.DeviceType,
            device.IsEnabled,
            device.ReconnectPeriod,
            device.Authentication,
            device.CredentialId,
            device.Settings);

    /// <summary>The configuration of <paramref name="tag"/> with its identifier and device reference.</summary>
    // SDS-CFG-05, SDS-CFG-30 — Tag to TagDto, runtime and alarm fields left out
    public static TagDto ToDto(Tag tag) =>
        new(
            tag.Id,
            tag.DeviceId,
            tag.Name,
            tag.Description,
            tag.TagType,
            tag.DataAccess,
            tag.DataType,
            tag.Address,
            tag.EngineeringUnit,
            tag.RawMin,
            tag.RawMax,
            tag.ScaledMin,
            tag.ScaledMax,
            tag.DecimalPlaces,
            tag.ScanRate,
            tag.Deadband,
            tag.IsEnabled);

    /// <summary>
    /// A new <see cref="Device"/> with the items present in a validated request body. Omitted items keep their default value.
    /// </summary>
    // SDS-CFG-28 — New Device, copying only items present in the request
    public static Device ToDevice(JsonObject body)
    {
        var device = new Device();
        if (body.TryGetPropertyValue(DeviceItems.Name, out var name))
        {
            device.Name = name!.GetValue<string>();
        }

        if (body.TryGetPropertyValue(DeviceItems.Description, out var description))
        {
            device.Description = description!.GetValue<string>();
        }

        if (body.TryGetPropertyValue(DeviceItems.DeviceType, out var deviceType))
        {
            device.DeviceType = (DeviceType)deviceType!.GetValue<int>();
        }

        if (body.TryGetPropertyValue(DeviceItems.IsEnabled, out var isEnabled))
        {
            device.IsEnabled = isEnabled!.GetValue<bool>();
        }

        if (body.TryGetPropertyValue(DeviceItems.ReconnectPeriod, out var reconnectPeriod))
        {
            device.ReconnectPeriod = reconnectPeriod!.GetValue<int>();
        }

        if (body.TryGetPropertyValue(DeviceItems.Authentication, out var authentication))
        {
            device.Authentication = (DeviceAuthentication)authentication!.GetValue<int>();
        }

        if (body.TryGetPropertyValue(DeviceItems.CredentialId, out var credentialId))
        {
            device.CredentialId = credentialId is null ? null : Guid.Parse(credentialId.GetValue<string>());
        }

        if (body.TryGetPropertyValue(DeviceItems.Settings, out var settings))
        {
            device.Settings = settings!.GetValue<string>();
        }

        return device;
    }

    /// <summary>Copies every configuration field of <paramref name="source"/> onto <paramref name="target"/>. Entity fields stay.</summary>
    // SDS-CFG-17 — Copy every configuration field onto the stored Device
    public static void CopyConfiguration(Device source, Device target)
    {
        target.Name = source.Name;
        target.Description = source.Description;
        target.DeviceType = source.DeviceType;
        target.IsEnabled = source.IsEnabled;
        target.ReconnectPeriod = source.ReconnectPeriod;
        target.Authentication = source.Authentication;
        target.CredentialId = source.CredentialId;
        target.Settings = source.Settings;
    }
}
