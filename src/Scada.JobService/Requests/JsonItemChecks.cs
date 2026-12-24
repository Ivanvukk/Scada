using System.Text.Json;
using System.Text.Json.Nodes;

namespace Scada.JobService.Requests;

/// <summary>
/// Presence and JSON type checks of single request items, copied from the ManagementService.
/// </summary>
// SDS-JOB-112 — Own copy of JsonItemChecks
internal static class JsonItemChecks
{
    /// <summary>Message of a required item that is missing or JSON null.</summary>
    public const string Required = "A value is required.";

    /// <summary>Message of an empty name.</summary>
    public const string NameEmpty = "The name must not be empty.";

    /// <summary>Adds an error if <paramref name="item"/> is missing while required, or is not a JSON string.</summary>
    internal static void CheckString(JsonObject body, string item, bool required, ConfigurationErrors errors)
    {
        if (!HasValue(body, item, required, errors, out var node))
        {
            return;
        }

        if (!IsKind(node, JsonValueKind.String))
        {
            errors.Add(item, "The item must be a JSON string.");
        }
    }

    /// <summary>Adds an error if <paramref name="item"/> has a value that is not true or false.</summary>
    internal static void CheckBoolean(JsonObject body, string item, ConfigurationErrors errors)
    {
        if (!HasValue(body, item, required: false, errors, out var node))
        {
            return;
        }

        if (!IsKind(node, JsonValueKind.True) && !IsKind(node, JsonValueKind.False))
        {
            errors.Add(item, "The item must be true or false.");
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

    /// <summary>True if <paramref name="item"/> is present and not null. Adds the required error if it has no value while required.</summary>
    internal static bool HasValue(JsonObject body, string item, bool required, ConfigurationErrors errors, out JsonNode? node)
    {
        if (!Present(body, item, required, errors, out node))
        {
            return false;
        }

        if (node is not null)
        {
            return true;
        }

        if (required)
        {
            errors.Add(item, Required);
        }

        // A null optional item passes without a type check.
        return false;
    }

    /// <summary>Adds the empty name error if <paramref name="item"/> is the JSON string "", without trimming.</summary>
    internal static void CheckNotEmpty(JsonObject body, string item, ConfigurationErrors errors)
    {
        if (body.TryGetPropertyValue(item, out var node) && IsKind(node, JsonValueKind.String) && node!.GetValue<string>().Length == 0)
        {
            errors.Add(item, NameEmpty);
        }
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
