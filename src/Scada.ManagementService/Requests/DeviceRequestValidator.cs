using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Scada.Domain.Devices;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.Requests;

/// <summary>
/// Finds the configuration errors of a device create or update request.
/// </summary>
internal sealed class DeviceRequestValidator(ManagementDbContext db)
{
    /// <summary>Message of a missing required item.</summary>
    public const string Required = "The item is required.";

    /// <summary>Message of a name used by another device.</summary>
    public const string NameTaken = "Another device has this name.";

    /// <summary>
    /// Checks the items of <paramref name="body"/> and the name uniqueness. <paramref name="deviceId"/> is the updated device, or null on create.
    /// </summary>
    public async Task<ConfigurationErrors> ValidateAsync(JsonObject body, Guid? deviceId, CancellationToken cancellationToken)
    {
        var errors = new ConfigurationErrors();
        CheckItems(body, errors);
        if (body.TryGetPropertyValue(DeviceItems.Name, out var node) && IsKind(node, JsonValueKind.String))
        {
            await CheckNameAsync(node!.GetValue<string>(), deviceId, errors, cancellationToken);
        }

        return errors;
    }

    /// <summary>Checks presence, JSON type, and enumeration values of every device item.</summary>
    // SDS-CFG-24 — Required items, JSON types, and defined enum values only
    internal static void CheckItems(JsonObject body, ConfigurationErrors errors)
    {
        CheckString(body, DeviceItems.Name, required: true, errors);
        CheckString(body, DeviceItems.Description, required: false, errors);
        CheckEnum<DeviceType>(body, DeviceItems.DeviceType, required: true, errors);
        CheckBoolean(body, DeviceItems.IsEnabled, errors);
        CheckInt32(body, DeviceItems.ReconnectPeriod, errors);
        CheckEnum<DeviceAuthentication>(body, DeviceItems.Authentication, required: false, errors);
        CheckGuidOrNull(body, DeviceItems.CredentialId, errors);
        CheckString(body, DeviceItems.Settings, required: true, errors);
    }

    // SDS-CFG-26 — Ordinal name clash with another non-archived device
    private async Task CheckNameAsync(string name, Guid? deviceId, ConfigurationErrors errors, CancellationToken cancellationToken)
    {
        var ownId = deviceId ?? Guid.Empty;
        if (await db.Devices.AnyAsync(d => d.Name == name && d.Id != ownId, cancellationToken))
        {
            errors.Add(DeviceItems.Name, NameTaken);
        }
    }

    /// <summary>Adds an error if <paramref name="item"/> is missing while required, or is not a JSON string.</summary>
    internal static void CheckString(JsonObject body, string item, bool required, ConfigurationErrors errors)
    {
        if (!Present(body, item, required, errors, out var node))
        {
            return;
        }

        if (!IsKind(node, JsonValueKind.String))
        {
            errors.Add(item, "The item must be a JSON string.");
        }
    }

    /// <summary>Adds an error if <paramref name="item"/> is present and is not true or false.</summary>
    internal static void CheckBoolean(JsonObject body, string item, ConfigurationErrors errors)
    {
        if (!Present(body, item, required: false, errors, out var node))
        {
            return;
        }

        if (!IsKind(node, JsonValueKind.True) && !IsKind(node, JsonValueKind.False))
        {
            errors.Add(item, "The item must be true or false.");
        }
    }

    /// <summary>Adds an error if <paramref name="item"/> is present and is not a 32-bit integer.</summary>
    internal static void CheckInt32(JsonObject body, string item, ConfigurationErrors errors)
    {
        if (Present(body, item, required: false, errors, out var node) && !TryGetInt32(node, out _))
        {
            errors.Add(item, "The item must be a 32-bit integer.");
        }
    }

    /// <summary>Adds an error if <paramref name="item"/> is missing while required, not an integer, or not a defined value.</summary>
    internal static void CheckEnum<TEnum>(JsonObject body, string item, bool required, ConfigurationErrors errors)
        where TEnum : struct, Enum
    {
        if (!Present(body, item, required, errors, out var node))
        {
            return;
        }

        if (!TryGetInt32(node, out var value))
        {
            errors.Add(item, "The item must be an integer.");
        }
        else if (!Enum.IsDefined(typeof(TEnum), value))
        {
            errors.Add(item, "The item is not a defined value.");
        }
    }

    /// <summary>Adds an error if <paramref name="item"/> is present and is neither null nor a GUID string.</summary>
    internal static void CheckGuidOrNull(JsonObject body, string item, ConfigurationErrors errors)
    {
        if (!body.TryGetPropertyValue(item, out var node) || node is null)
        {
            return;
        }

        if (!IsKind(node, JsonValueKind.String) || !Guid.TryParse(node.GetValue<string>(), out _))
        {
            errors.Add(item, "The item must be a GUID string or null.");
        }
    }

    /// <summary>True if <paramref name="item"/> is present. Adds the required error if it is missing while required.</summary>
    internal static bool Present(JsonObject body, string item, bool required, ConfigurationErrors errors, out JsonNode? node)
    {
        if (body.TryGetPropertyValue(item, out node))
        {
            return true;
        }

        if (required)
        {
            errors.Add(item, Required);
        }

        return false;
    }

    /// <summary>True if <paramref name="node"/> is a JSON value of <paramref name="kind"/>.</summary>
    internal static bool IsKind(JsonNode? node, JsonValueKind kind) => node is JsonValue && node.GetValueKind() == kind;

    /// <summary>True if <paramref name="node"/> is a JSON number that fits a 32-bit integer.</summary>
    internal static bool TryGetInt32(JsonNode? node, out int value)
    {
        value = 0;
        return IsKind(node, JsonValueKind.Number) && node!.AsValue().TryGetValue(out value);
    }
}
