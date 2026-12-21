using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Scada.Domain.Devices;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Persistence;
using static Scada.ManagementService.Requests.JsonItemChecks;

namespace Scada.ManagementService.Requests;

/// <summary>
/// Finds the configuration errors of a device create or update request.
/// </summary>
internal sealed class DeviceRequestValidator(ManagementDbContext db)
{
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
        // SDS-CFG-72 — Empty name is an error, no trimming
        CheckNotEmpty(body, DeviceItems.Name, errors);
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
}
