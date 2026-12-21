using System.Text.Json;
using System.Text.Json.Nodes;

namespace Scada.ManagementService.Requests;

/// <summary>
/// Presence, JSON type, and enumeration checks of single request items, shared by the request validators.
/// </summary>
// SDS-CFG-70 — Shared JSON item checks of the request validators
internal static class JsonItemChecks
{
    /// <summary>Message of a missing required item.</summary>
    public const string Required = "The item is required.";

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
