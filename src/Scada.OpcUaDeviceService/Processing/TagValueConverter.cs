using System.Globalization;
using Opc.Ua;
using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Converts a value received from the server to the CLR type of the tag's data type.
/// </summary>
public static class TagValueConverter
{
    /// <summary>
    /// Converts a server value to the CLR type of <paramref name="dataType"/>.
    /// </summary>
    /// <param name="value">Value as received from the server.</param>
    /// <param name="dataType">Data type configured for the tag.</param>
    /// <param name="result">Converted value, <c>null</c> for a null value or on failure.</param>
    /// <returns><c>false</c> on a conversion failure.</returns>
    // SDS-OPC-87 — Convert a server value to the tag's CLR type
    public static bool TryConvert(Variant value, DataType dataType, out object? result)
    {
        result = null;
        // SDS-OPC-305 — Null or empty localized text converts as an empty string
        if (value.TypeInfo.BuiltInType == BuiltInType.LocalizedText && value.TypeInfo.ValueRank == ValueRanks.Scalar
            && (value.IsNull || value.AsBoxedObject() is not LocalizedText { Text.Length: > 0 }))
        {
            return TryConvert(string.Empty, dataType, out result);
        }

        if (value.IsNull)
        {
            return true;
        }

        // SDS-OPC-89 — Arrays, matrices and ExtensionObject values cannot be converted
        if (value.TypeInfo.ValueRank != ValueRanks.Scalar || value.TypeInfo.BuiltInType == BuiltInType.ExtensionObject)
        {
            return false;
        }

        // SDS-OPC-88 — LocalizedText as its text, DateTime as ISO 8601 UTC
        var source = value.AsBoxedObject() switch
        {
            LocalizedText text => text.Text,
            DateTimeUtc dateTime => dateTime.ToDateTime().ToString("O", CultureInfo.InvariantCulture),
            var other => other
        };

        return TryConvert(source, dataType, out result);
    }

    /// <summary>
    /// Converts a CLR value to the CLR type of <paramref name="dataType"/>.
    /// </summary>
    /// <param name="source">CLR value to convert.</param>
    /// <param name="dataType">Data type configured for the tag.</param>
    /// <param name="result">Converted value, <c>null</c> for a null value or on failure.</param>
    /// <returns><c>false</c> on a conversion failure.</returns>
    public static bool TryConvert(object? source, DataType dataType, out object? result)
    {
        result = null;
        if (source is null)
        {
            return true;
        }

        // SDS-OPC-241 — Non-finite source fails before any conversion
        if (source is double d && !double.IsFinite(d) || source is float f && !float.IsFinite(f))
        {
            return false;
        }

        try
        {
            result = dataType switch
            {
                DataType.Byte or DataType.Int16 or DataType.Int32 or DataType.Int64 => ToInteger(source, dataType),
                // SDS-OPC-87 — Non-integer types use Convert.ChangeType, invariant culture
                _ => Convert.ChangeType(source, ToClrType(dataType), CultureInfo.InvariantCulture)
            };
        }
        // SDS-OPC-218 — Overflow and other conversion errors are conversion failures
        catch (Exception ex) when (ex is OverflowException or InvalidCastException or FormatException or ArgumentException)
        {
            result = null;
            return false;
        }

        // SDS-OPC-219, SDS-OPC-242 — Non-finite float or double result fails
        if (result is float single && !float.IsFinite(single) || result is double dbl && !double.IsFinite(dbl))
        {
            result = null;
            return false;
        }

        return true;
    }

    // SDS-OPC-215, SDS-OPC-216, SDS-OPC-217 — Round half away from zero, then checked narrowing
    private static object ToInteger(object source, DataType dataType) => source switch
    {
        double d => NarrowChecked(Math.Round(d, MidpointRounding.AwayFromZero), dataType),
        float f => NarrowChecked(Math.Round((double)f, MidpointRounding.AwayFromZero), dataType),
        decimal m => NarrowChecked(Math.Round(m, MidpointRounding.AwayFromZero), dataType),
        string s => NarrowChecked(Math.Round(decimal.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture), MidpointRounding.AwayFromZero), dataType),
        sbyte or byte or short or ushort or int or uint or long => NarrowChecked(Convert.ToDecimal(source, CultureInfo.InvariantCulture), dataType),
        ulong u => NarrowChecked((decimal)u, dataType),
        // SDS-OPC-252 — Boolean true is 1, false is 0
        bool b => NarrowChecked(b ? 1m : 0m, dataType),
        _ => Convert.ChangeType(source, ToClrType(dataType), CultureInfo.InvariantCulture)
    };

    // SDS-OPC-217 — C# checked explicit conversion from double
    private static object NarrowChecked(double rounded, DataType dataType) => dataType switch
    {
        // SDS-OPC-253 — Byte narrows to unsigned System.Byte
        DataType.Byte => (object)checked((byte)rounded),
        DataType.Int16 => checked((short)rounded),
        DataType.Int32 => checked((int)rounded),
        _ => checked((long)rounded)
    };

    // SDS-OPC-217 — C# checked explicit conversion from decimal
    private static object NarrowChecked(decimal rounded, DataType dataType) => dataType switch
    {
        // SDS-OPC-253 — Byte narrows to unsigned System.Byte
        DataType.Byte => (object)checked((byte)rounded),
        DataType.Int16 => checked((short)rounded),
        DataType.Int32 => checked((int)rounded),
        _ => checked((long)rounded)
    };

    private static Type ToClrType(DataType dataType) => dataType switch
    {
        DataType.Boolean => typeof(bool),
        // SDS-OPC-253 — Byte maps to System.Byte
        DataType.Byte => typeof(byte),
        DataType.Int16 => typeof(short),
        DataType.Int32 => typeof(int),
        DataType.Int64 => typeof(long),
        DataType.Float => typeof(float),
        DataType.Double => typeof(double),
        DataType.String => typeof(string),
        _ => throw new ArgumentOutOfRangeException(nameof(dataType), dataType, null)
    };
}
