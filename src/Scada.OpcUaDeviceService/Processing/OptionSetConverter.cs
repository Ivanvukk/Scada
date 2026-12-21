using System.Text.Json.Nodes;
using Opc.Ua;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Converts an OptionSet bit mask to its integer and the names of its set bits.
/// </summary>
internal static class OptionSetConverter
{
    /// <summary>
    /// Returns the name of each bit of an OptionSetValues property, skipping bits without a name.
    /// </summary>
    /// <param name="optionSetValues">Value of the OptionSetValues property, one entry per bit.</param>
    /// <returns>The name per bit index.</returns>
    // SDS-EMAP-128 — Bit names from the OptionSetValues property
    internal static IReadOnlyDictionary<long, string> Names(ArrayOf<LocalizedText> optionSetValues)
    {
        var names = new Dictionary<long, string>();
        var bit = 0;
        foreach (var text in optionSetValues.Span)
        {
            if (!string.IsNullOrEmpty(text.Text))
            {
                names[bit] = text.Text;
            }

            bit++;
        }

        return names;
    }

    /// <summary>
    /// Returns the name of each bit of an OptionSet data type, skipping bits without a name.
    /// </summary>
    /// <param name="definition">EnumDefinition of the data type, with <see cref="EnumDefinition.IsOptionSet"/> true.</param>
    /// <returns>The name per bit index.</returns>
    // SDS-EMAP-133 — Bit names from the EnumDefinition of an OptionSet data type
    internal static IReadOnlyDictionary<long, string> Names(EnumDefinition definition)
    {
        var names = new Dictionary<long, string>();
        foreach (var field in definition.Fields.Span)
        {
            if (!string.IsNullOrEmpty(field.Name))
            {
                names[field.Value] = field.Name;
            }
        }

        return names;
    }

    /// <summary>
    /// Converts an unsigned integer bit mask to the JSON object <c>{ "value", "names" }</c>.
    /// </summary>
    /// <param name="value">Value as received from the server.</param>
    /// <param name="names">Name per bit index.</param>
    /// <param name="result">The JSON object, <c>null</c> on failure.</param>
    /// <returns><c>false</c> when the value is not an unsigned integer.</returns>
    // SDS-EMAP-129, SDS-EMAP-130 — Value and set-bit names, unsigned integers only
    internal static bool TryConvert(object? value, IReadOnlyDictionary<long, string> names, out object? result)
    {
        result = null;
        ulong mask;
        switch (value)
        {
            case byte or ushort or uint or ulong:
                mask = Convert.ToUInt64(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
            default:
                return false;
        }

        var setNames = new JsonArray();
        for (var bit = 0; bit < 64; bit++)
        {
            if ((mask & (1UL << bit)) != 0 && names.TryGetValue(bit, out var name))
            {
                setNames.Add(name);
            }
        }

        result = new JsonObject { ["value"] = mask, ["names"] = setNames };
        return true;
    }
}
