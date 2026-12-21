using Opc.Ua;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Converts a multi-state discrete value to its integer and the name of the matching EnumValues entry.
/// </summary>
internal static class MultiStateConverter
{
    /// <summary>
    /// Returns the name of each entry of an EnumValues property.
    /// </summary>
    /// <param name="enumValues">Value of the EnumValues property.</param>
    /// <returns>The display name text per integer value.</returns>
    // SDS-EMAP-131 — Names of the EnumValueType entries
    internal static IReadOnlyDictionary<long, string> Names(ArrayOf<EnumValueType> enumValues)
    {
        var names = new Dictionary<long, string>();
        foreach (var entry in enumValues.Span)
        {
            // SDS-EMAP-132 — Entry without DisplayName text left out
            if (!string.IsNullOrEmpty(entry.DisplayName.Text))
            {
                names[entry.Value] = entry.DisplayName.Text;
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
    // SDS-EMAP-132 — JSON object with value and matching name
    internal static bool TryConvert(object? value, IReadOnlyDictionary<long, string> names, out object? result)
        => EnumerationConverter.TryConvert(value, names, out result);
}
