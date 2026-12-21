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

    /// <summary>
    /// A new <see cref="Tag"/> with the items present in a validated request body. Omitted items keep their default value.
    /// </summary>
    // SDS-CFG-48 — New Tag, copying only items present in the request
    public static Tag ToTag(JsonObject body)
    {
        var tag = new Tag();
        if (body.TryGetPropertyValue(TagItems.DeviceId, out var deviceId))
        {
            tag.DeviceId = deviceId is null ? null : Guid.Parse(deviceId.GetValue<string>());
        }

        if (body.TryGetPropertyValue(TagItems.Name, out var name))
        {
            tag.Name = name!.GetValue<string>();
        }

        if (body.TryGetPropertyValue(TagItems.Description, out var description))
        {
            tag.Description = description!.GetValue<string>();
        }

        if (body.TryGetPropertyValue(TagItems.TagType, out var tagType))
        {
            tag.TagType = (TagType)tagType!.GetValue<int>();
        }

        if (body.TryGetPropertyValue(TagItems.DataAccess, out var dataAccess))
        {
            tag.DataAccess = (DataAccess)dataAccess!.GetValue<int>();
        }

        if (body.TryGetPropertyValue(TagItems.DataType, out var dataType))
        {
            tag.DataType = (DataType)dataType!.GetValue<int>();
        }

        if (body.TryGetPropertyValue(TagItems.Address, out var address))
        {
            tag.Address = address!.GetValue<string>();
        }

        if (body.TryGetPropertyValue(TagItems.EngineeringUnit, out var engineeringUnit))
        {
            tag.EngineeringUnit = engineeringUnit!.GetValue<string>();
        }

        if (body.TryGetPropertyValue(TagItems.RawMin, out var rawMin))
        {
            tag.RawMin = rawMin?.GetValue<double>();
        }

        if (body.TryGetPropertyValue(TagItems.RawMax, out var rawMax))
        {
            tag.RawMax = rawMax?.GetValue<double>();
        }

        if (body.TryGetPropertyValue(TagItems.ScaledMin, out var scaledMin))
        {
            tag.ScaledMin = scaledMin?.GetValue<double>();
        }

        if (body.TryGetPropertyValue(TagItems.ScaledMax, out var scaledMax))
        {
            tag.ScaledMax = scaledMax?.GetValue<double>();
        }

        if (body.TryGetPropertyValue(TagItems.DecimalPlaces, out var decimalPlaces))
        {
            tag.DecimalPlaces = decimalPlaces!.GetValue<int>();
        }

        if (body.TryGetPropertyValue(TagItems.ScanRate, out var scanRate))
        {
            tag.ScanRate = scanRate!.GetValue<int>();
        }

        if (body.TryGetPropertyValue(TagItems.Deadband, out var deadband))
        {
            tag.Deadband = deadband!.GetValue<double>();
        }

        if (body.TryGetPropertyValue(TagItems.IsEnabled, out var isEnabled))
        {
            tag.IsEnabled = isEnabled!.GetValue<bool>();
        }

        return tag;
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

    /// <summary>Copies every configuration field of <paramref name="source"/>, including the device reference, onto <paramref name="target"/>. Entity fields stay.</summary>
    // SDS-CFG-40, SDS-CFG-62 — Copy every configuration field, DeviceId included
    public static void CopyConfiguration(Tag source, Tag target)
    {
        target.DeviceId = source.DeviceId;
        target.Name = source.Name;
        target.Description = source.Description;
        target.TagType = source.TagType;
        target.DataAccess = source.DataAccess;
        target.DataType = source.DataType;
        target.Address = source.Address;
        target.EngineeringUnit = source.EngineeringUnit;
        target.RawMin = source.RawMin;
        target.RawMax = source.RawMax;
        target.ScaledMin = source.ScaledMin;
        target.ScaledMax = source.ScaledMax;
        target.DecimalPlaces = source.DecimalPlaces;
        target.ScanRate = source.ScanRate;
        target.Deadband = source.Deadband;
        target.IsEnabled = source.IsEnabled;
    }
}
