using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scada.Domain.Tags;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Persistence;
using static Scada.ManagementService.Requests.DeviceRequestValidator;

namespace Scada.ManagementService.Requests;

/// <summary>
/// Finds the configuration errors of a tag create or update request.
/// </summary>
internal sealed class TagRequestValidator(ManagementDbContext db)
{
    /// <summary>Message of a name used by another tag.</summary>
    public const string NameTaken = "Another tag has this name.";

    /// <summary>Message of a device reference to a missing or archived device.</summary>
    public const string DeviceNotFound = "No device has this id.";

    /// <summary>
    /// Checks the items of <paramref name="body"/>, the name uniqueness, and on update the device reference.
    /// <paramref name="tagId"/> is the updated tag, or null on create.
    /// </summary>
    public async Task<ConfigurationErrors> ValidateAsync(JsonObject body, Guid? tagId, CancellationToken cancellationToken)
    {
        var errors = new ConfigurationErrors();
        CheckItems(body, errors);
        if (body.TryGetPropertyValue(TagItems.Name, out var name) && IsKind(name, JsonValueKind.String))
        {
            await CheckNameAsync(name!.GetValue<string>(), tagId, errors, cancellationToken);
        }

        if (tagId is not null)
        {
            await CheckDeviceAsync(body, errors, cancellationToken);
        }

        return errors;
    }

    /// <summary>
    /// The name error of a save that violated the unique index on tag names, or null for any other failure.
    /// </summary>
    // SDS-CFG-47 — Tag name index violation as the name error
    public static ConfigurationErrors? NameConflict(DbUpdateException exception)
    {
        if (exception.InnerException is not PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: TagConfiguration.NameIndex,
            })
        {
            return null;
        }

        var errors = new ConfigurationErrors();
        errors.Add(TagItems.Name, NameTaken);
        return errors;
    }

    /// <summary>Checks presence, JSON type, and enumeration values of every tag item except the device reference.</summary>
    // SDS-CFG-45 — Required items, JSON types, and defined enum values only
    internal static void CheckItems(JsonObject body, ConfigurationErrors errors)
    {
        CheckString(body, TagItems.Name, required: true, errors);
        CheckString(body, TagItems.Description, required: false, errors);
        CheckEnum<TagType>(body, TagItems.TagType, required: true, errors);
        CheckEnum<DataAccess>(body, TagItems.DataAccess, required: false, errors);
        CheckEnum<DataType>(body, TagItems.DataType, required: true, errors);
        CheckString(body, TagItems.Address, required: true, errors);
        CheckString(body, TagItems.EngineeringUnit, required: false, errors);
        CheckNumberOrNull(body, TagItems.RawMin, errors);
        CheckNumberOrNull(body, TagItems.RawMax, errors);
        CheckNumberOrNull(body, TagItems.ScaledMin, errors);
        CheckNumberOrNull(body, TagItems.ScaledMax, errors);
        CheckInt32(body, TagItems.DecimalPlaces, errors);
        CheckInt32(body, TagItems.ScanRate, errors);
        CheckNumber(body, TagItems.Deadband, errors);
        CheckBoolean(body, TagItems.IsEnabled, errors);
    }

    // SDS-CFG-46 — Ordinal name clash with any other tag
    private async Task CheckNameAsync(string name, Guid? tagId, ConfigurationErrors errors, CancellationToken cancellationToken)
    {
        var ownId = tagId ?? Guid.Empty;
        if (await db.Tags.AnyAsync(t => t.Name == name && t.Id != ownId, cancellationToken))
        {
            errors.Add(TagItems.Name, NameTaken);
        }
    }

    private async Task CheckDeviceAsync(JsonObject body, ConfigurationErrors errors, CancellationToken cancellationToken)
    {
        // SDS-CFG-65 — Update without a deviceId property is an error, null passes
        if (!Present(body, TagItems.DeviceId, required: true, errors, out var node) || node is null)
        {
            return;
        }

        // SDS-CFG-45 — Device reference is a GUID string or null
        if (!IsKind(node, JsonValueKind.String) || !Guid.TryParse(node.GetValue<string>(), out var deviceId))
        {
            errors.Add(TagItems.DeviceId, "The item must be a GUID string or null.");
            return;
        }

        // SDS-CFG-49 — Device reference must name a non-archived device
        if (!await db.Devices.AnyAsync(d => d.Id == deviceId, cancellationToken))
        {
            errors.Add(TagItems.DeviceId, DeviceNotFound);
        }
    }

    private static void CheckNumber(JsonObject body, string item, ConfigurationErrors errors)
    {
        if (Present(body, item, required: false, errors, out var node) && !TryGetDouble(node, out _))
        {
            errors.Add(item, "The item must be a number.");
        }
    }

    private static void CheckNumberOrNull(JsonObject body, string item, ConfigurationErrors errors)
    {
        if (Present(body, item, required: false, errors, out var node) && node is not null && !TryGetDouble(node, out _))
        {
            errors.Add(item, "The item must be a number or null.");
        }
    }

    private static bool TryGetDouble(JsonNode? node, out double value)
    {
        value = 0;
        return IsKind(node, JsonValueKind.Number) && node!.AsValue().TryGetValue(out value);
    }
}
