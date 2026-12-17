using System.Globalization;
using System.Text.Json;
using Opc.Ua;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Writing;

/// <summary>
/// Converts the JSON value of a write request to the built-in server data type of the tag's node.
/// </summary>
// SDS-OPC-115 — Write value to the cached BuiltInType, invariant culture
internal static class WriteValueConverter
{
    /// <summary>
    /// Converts a write value to a <see cref="Variant"/> of <paramref name="builtInType"/>.
    /// </summary>
    /// <param name="value">JSON value of the request.</param>
    /// <param name="builtInType">Built-in server data type of the node.</param>
    /// <param name="result">The converted value, or <see cref="Variant.Null"/> on failure.</param>
    /// <returns><c>null</c> on success, otherwise <see cref="WriteRejectReason.ConversionFailed"/> or <see cref="WriteRejectReason.OutOfRange"/>.</returns>
    public static WriteRejectReason? TryConvert(JsonElement value, BuiltInType builtInType, out Variant result)
    {
        result = Variant.Null;
        if (Source(value) is not { } source)
        {
            return WriteRejectReason.ConversionFailed;
        }

        try
        {
            switch (builtInType)
            {
                case BuiltInType.Boolean:
                    result = Variant.From(Convert.ToBoolean(source, CultureInfo.InvariantCulture));
                    return null;
                case >= BuiltInType.SByte and <= BuiltInType.UInt64:
                    result = ToInteger(source, builtInType);
                    return null;
                case BuiltInType.Float:
                    return ToFloat(source, out result);
                case BuiltInType.Double:
                    result = Variant.From(Convert.ToDouble(source, CultureInfo.InvariantCulture));
                    return null;
                case BuiltInType.String:
                    result = Variant.From(Convert.ToString(source, CultureInfo.InvariantCulture) ?? string.Empty);
                    return null;
                default:
                    return WriteRejectReason.ConversionFailed;
            }
        }
        // SDS-OPC-220 — Overflow of the narrowing is out of range
        catch (OverflowException)
        {
            result = Variant.Null;
            return WriteRejectReason.OutOfRange;
        }
        // SDS-OPC-116 — Any other conversion error is a conversion failure
        catch (Exception ex) when (ex is FormatException or InvalidCastException or ArgumentException)
        {
            result = Variant.Null;
            return WriteRejectReason.ConversionFailed;
        }
    }

    // SDS-OPC-115 — A JSON number, boolean, or string, as a CLR value
    private static object? Source(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
        JsonValueKind.Number when value.TryGetDouble(out var number) => number,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => value.GetString(),
        _ => null
    };

    // SDS-OPC-220, SDS-OPC-222 — Round half away from zero, then checked narrowing
    private static Variant ToInteger(object source, BuiltInType builtInType)
    {
        var rounded = Math.Round(ToDecimal(source), MidpointRounding.AwayFromZero);
        return builtInType switch
        {
            BuiltInType.SByte => Variant.From(checked((sbyte)rounded)),
            BuiltInType.Byte => Variant.From(checked((byte)rounded)),
            BuiltInType.Int16 => Variant.From(checked((short)rounded)),
            BuiltInType.UInt16 => Variant.From(checked((ushort)rounded)),
            BuiltInType.Int32 => Variant.From(checked((int)rounded)),
            BuiltInType.UInt32 => Variant.From(checked((uint)rounded)),
            BuiltInType.Int64 => Variant.From(checked((long)rounded)),
            _ => Variant.From(checked((ulong)rounded))
        };
    }

    // SDS-OPC-222 — Strings parse as invariant decimal before rounding
    private static decimal ToDecimal(object source) => source switch
    {
        decimal number => number,
        double number => checked((decimal)number),
        string text => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
        _ => Convert.ToDecimal(source, CultureInfo.InvariantCulture)
    };

    // SDS-OPC-220 — Finite value becoming infinite float is out of range
    private static WriteRejectReason? ToFloat(object source, out Variant result)
    {
        var number = Convert.ToDouble(source, CultureInfo.InvariantCulture);
        var single = (float)number;
        if (double.IsFinite(number) && !float.IsFinite(single))
        {
            result = Variant.Null;
            return WriteRejectReason.OutOfRange;
        }

        result = Variant.From(single);
        return null;
    }
}
