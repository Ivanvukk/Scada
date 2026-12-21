using System.Text.Json.Nodes;
using Opc.Ua;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Converts an Enumeration value to its integer and the name from the EnumDefinition of its data type.
/// </summary>
internal static class EnumerationConverter
{
    /// <summary>
    /// Returns the name of each value of an EnumDefinition.
    /// </summary>
    /// <param name="definition">EnumDefinition of the data type.</param>
    /// <returns>The name per integer value.</returns>
    // SDS-EMAP-34 — Names from the EnumDefinition of the data type
    internal static IReadOnlyDictionary<long, string> Names(EnumDefinition definition)
    {
        var names = new Dictionary<long, string>();
        foreach (var field in definition.Fields.Span)
        {
            // SDS-EMAP-35 — Field without a name left out
            if (!string.IsNullOrEmpty(field.Name))
            {
                names[field.Value] = field.Name;
            }
        }

        return names;
    }

    /// <summary>
    /// Converts an integer value to the JSON object <c>{ "value", "name" }</c>.
    /// </summary>
    /// <param name="value">Value as received from the server.</param>
    /// <param name="names">Name per integer value.</param>
    /// <param name="result">The JSON object, <c>null</c> on failure.</param>
    /// <returns><c>false</c> when the value is not an integer.</returns>
    // SDS-EMAP-35 — JSON object with value and name
    internal static bool TryConvert(object? value, IReadOnlyDictionary<long, string> names, out object? result)
    {
        result = null;
        if (!TryToInt64(value, out var integer))
        {
            return false;
        }

        result = new JsonObject { ["value"] = integer, ["name"] = names.TryGetValue(integer, out var name) ? name : null };
        return true;
    }

    /// <summary>
    /// Reads an integer of any CLR integer type as <see cref="long"/>.
    /// </summary>
    /// <param name="value">Boxed value.</param>
    /// <param name="integer">The integer.</param>
    /// <returns><c>false</c> for a non-integer or an unsigned value above <see cref="long.MaxValue"/>.</returns>
    internal static bool TryToInt64(object? value, out long integer)
    {
        switch (value)
        {
            case sbyte or byte or short or ushort or int or uint or long:
                integer = Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
                return true;
            case ulong u when u <= long.MaxValue:
                integer = (long)u;
                return true;
            default:
                integer = 0;
                return false;
        }
    }
}
