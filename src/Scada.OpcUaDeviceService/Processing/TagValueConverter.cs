using System.Collections;
using System.Globalization;
using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Converts a value received from the server to the CLR type of the tag's data type,
/// or an array or structure to JSON.
/// </summary>
public static class TagValueConverter
{
    // SDS-OPC-343 — Message context of the SDK JSON encoder
    private static readonly ServiceMessageContext EncoderContext = ServiceMessageContext.CreateEmpty(DefaultTelemetry.Create(_ => { }));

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

        // SDS-OPC-319, SDS-OPC-325 — Array as JSON array, returned as is
        if (value.TypeInfo.ValueRank != ValueRanks.Scalar)
        {
            return TryArrayToJson(value.AsBoxedObject(), out result);
        }

        // SDS-OPC-320, SDS-OPC-343, SDS-OPC-325 — Structure as JSON object, returned as is
        if (value.TypeInfo.BuiltInType == BuiltInType.ExtensionObject)
        {
            return TryStructureToJson(value.AsBoxedObject(), out result);
        }

        // SDS-OPC-88 — LocalizedText as its text, DateTime as ISO 8601 UTC
        var source = value.AsBoxedObject() switch
        {
            LocalizedText text => text.Text,
            DateTimeUtc dateTime => dateTime.ToDateTime().ToString("O", CultureInfo.InvariantCulture),
            // SDS-OPC-382 — Scalar ByteString as Base64 string
            ByteString bytes => Convert.ToBase64String(bytes.Span),
            var other => other
        };

        return TryConvert(source, dataType, out result);
    }

    /// <summary>
    /// Converts a server value with the value kind converter of <paramref name="kind"/>, or as <see cref="TryConvert(Variant, DataType, out object?)"/>
    /// when <paramref name="kind"/> is <c>null</c>, the value is null, or the value has a shape the converter does not take.
    /// </summary>
    /// <param name="value">Value as received from the server.</param>
    /// <param name="dataType">Data type configured for the tag.</param>
    /// <param name="kind">Value kind converter of the tag, or <c>null</c>.</param>
    /// <param name="result">Converted value, <c>null</c> for a null value or on failure.</param>
    /// <returns><c>false</c> on a conversion failure.</returns>
    // SDS-CMP-56 — Converter chosen by the tag's value kind
    internal static bool TryConvert(Variant value, DataType dataType, ValueKind? kind, out object? result)
    {
        if (kind is null || value.IsNull || value.TypeInfo.ValueRank != ValueRanks.Scalar)
        {
            return TryConvert(value, dataType, out result);
        }

        var boxed = value.AsBoxedObject();
        switch (kind.Type)
        {
            case ValueKindType.Enumeration:
                return EnumerationConverter.TryConvert(boxed, kind.Names, out result);
            case ValueKindType.OptionSet:
                return OptionSetConverter.TryConvert(boxed, kind.Names, out result);
            case ValueKindType.MultiState:
                return MultiStateConverter.TryConvert(boxed, kind.Names, out result);
            // SDS-CMP-52 — Duration published as the double in milliseconds
            case ValueKindType.Duration when boxed is double milliseconds:
                result = double.IsFinite(milliseconds) ? milliseconds : null;
                return result is not null;
            // SDS-CMP-53 — Image ByteString as byte[], written as Base64
            case ValueKindType.Image when boxed is ByteString bytes:
                result = bytes.ToArray();
                return true;
            default:
                return TryConvert(value, dataType, out result);
        }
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
                // SDS-OPC-381 — Unsigned types take the integer path
                DataType.UInt16 or DataType.UInt32 or DataType.UInt64 => ToInteger(source, dataType),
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

    /// <summary>
    /// Reports whether a server value holds a structure, as a scalar or as an array element.
    /// </summary>
    /// <param name="value">Value as received from the server.</param>
    /// <returns><c>true</c> when the value or one of its elements is an <see cref="ExtensionObject"/> or <see cref="IEncodeable"/>.</returns>
    // SDS-OPC-345 — Structure as scalar or array element
    public static bool ContainsStructure(Variant value)
    {
        if (value.IsNull)
        {
            return false;
        }

        var boxed = value.AsBoxedObject();
        if (value.TypeInfo.ValueRank == ValueRanks.Scalar)
        {
            return IsStructure(boxed);
        }

        if (boxed is IConvertableToArray convertible)
        {
            boxed = convertible.ToArray();
        }

        if (boxed is IEnumerable elements)
        {
            foreach (var element in elements)
            {
                if (IsStructure(element))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // SDS-OPC-345 — ExtensionObject or IEncodeable, also inside a Variant
    private static bool IsStructure(object? value) => value switch
    {
        Variant variant => !variant.IsNull && IsStructure(variant.AsBoxedObject()),
        ExtensionObject or IEncodeable => true,
        _ => false
    };

    // SDS-OPC-319, SDS-OPC-323 — JSON array of the converted elements
    private static bool TryArrayToJson(object? value, out object? result)
    {
        result = null;
        // SDS-OPC-319 — SDK arrays (ArrayOf) enumerate through their CLR array
        if (value is IConvertableToArray convertible)
        {
            value = convertible.ToArray();
        }

        if (value is not IEnumerable elements)
        {
            return false;
        }

        var array = new JsonArray();
        foreach (var element in elements)
        {
            if (!TryToJson(element, out var node))
            {
                return false;
            }

            array.Add(node);
        }

        result = array;
        return true;
    }

    // SDS-OPC-320, SDS-OPC-323 — JSON object with one member per named field
    private static bool TryStructureToJson(object? value, out object? result)
    {
        result = null;
        var body = value is ExtensionObject extension ? (extension.TryGetValue(out IEncodeable? encodeable) ? encodeable : null) : value;
        if (body is not IStructure structure)
        {
            // SDS-OPC-343 — Standard type without IStructure goes through the SDK encoder
            return body is IEncodeable standard && TryEncodeableToJson(standard, out result);
        }

        var fields = structure.GetFields();
        var json = new JsonObject();
        var index = 0;
        foreach (var field in fields)
        {
            if (!TryToJson(structure[index++], out var node))
            {
                return false;
            }

            json[field.Name ?? string.Empty] = node;
        }

        result = json;
        return true;
    }

    // SDS-OPC-343, SDS-OPC-344 — Encode with the SDK JSON encoder, parse to a JsonObject
    private static bool TryEncodeableToJson(IEncodeable encodeable, out object? result)
    {
        result = null;
        try
        {
            // SDS-OPC-344 — Verbose encoding gives one member per field
            using var encoder = new JsonEncoder(EncoderContext, JsonEncoderOptions.Verbose);
            encodeable.Encode(encoder);
            result = JsonNode.Parse(encoder.CloseAndReturnText()) as JsonObject;
        }
        catch (Exception ex) when (ex is ServiceResultException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            result = null;
        }

        return result is not null;
    }

    /// <summary>
    /// Converts one server value, array element, or structure field to JSON, recursing into arrays and structures.
    /// </summary>
    /// <param name="value">Value to convert, also a <see cref="Variant"/>.</param>
    /// <param name="node">The JSON value, <c>null</c> for a null value or on failure.</param>
    /// <returns><c>false</c> on a conversion failure.</returns>
    // SDS-OPC-88, SDS-OPC-323, SDS-CMP-77 — Convert one value, element, or field, recursing into nesting
    internal static bool TryToJson(object? value, out JsonNode? node)
    {
        node = null;
        object? nested;
        switch (value)
        {
            case null:
                return true;
            case Variant variant:
                return TryToJson(variant.IsNull ? null : variant.AsBoxedObject(), out node);
            // SDS-OPC-343 — Bare IEncodeable body takes the structure path
            case ExtensionObject or IStructure or IEncodeable:
                var structured = TryStructureToJson(value, out nested);
                node = nested as JsonNode;
                return structured;
            case string text:
                node = JsonValue.Create(text);
                return true;
            // SDS-OPC-305 — Localized text without text is an empty string
            case LocalizedText text:
                node = JsonValue.Create(text.Text ?? string.Empty);
                return true;
            case DateTimeUtc dateTime:
                node = JsonValue.Create(dateTime.ToDateTime().ToString("O", CultureInfo.InvariantCulture));
                return true;
            // SDS-OPC-382 — ByteString element or field as Base64 string
            case ByteString bytes:
                node = JsonValue.Create(Convert.ToBase64String(bytes.Span));
                return true;
            // SDS-OPC-241 — Non-finite element is a conversion failure
            case double d:
                node = double.IsFinite(d) ? JsonValue.Create(d) : null;
                return double.IsFinite(d);
            case float f:
                node = float.IsFinite(f) ? JsonValue.Create(f) : null;
                return float.IsFinite(f);
            case bool b:
                node = JsonValue.Create(b);
                return true;
            case sbyte or byte or short or ushort or int or uint or long:
                node = JsonValue.Create(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                return true;
            case ulong u:
                node = JsonValue.Create(u);
                return true;
            case decimal m:
                node = JsonValue.Create(m);
                return true;
            // SDS-OPC-97 — Enumerations as their integer value
            case Enum e:
                node = JsonValue.Create(Convert.ToInt64(e, CultureInfo.InvariantCulture));
                return true;
            case IEnumerable or IConvertableToArray:
                var array = TryArrayToJson(value, out nested);
                node = nested as JsonNode;
                return array;
            default:
                node = JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture));
                return true;
        }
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
        // SDS-OPC-381 — Checked narrowing to ushort, uint, ulong
        DataType.UInt16 => checked((ushort)rounded),
        DataType.UInt32 => checked((uint)rounded),
        DataType.UInt64 => checked((ulong)rounded),
        _ => checked((long)rounded)
    };

    // SDS-OPC-217 — C# checked explicit conversion from decimal
    private static object NarrowChecked(decimal rounded, DataType dataType) => dataType switch
    {
        // SDS-OPC-253 — Byte narrows to unsigned System.Byte
        DataType.Byte => (object)checked((byte)rounded),
        DataType.Int16 => checked((short)rounded),
        DataType.Int32 => checked((int)rounded),
        // SDS-OPC-381 — Checked narrowing to ushort, uint, ulong
        DataType.UInt16 => checked((ushort)rounded),
        DataType.UInt32 => checked((uint)rounded),
        DataType.UInt64 => checked((ulong)rounded),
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
        // SDS-OPC-381 — Unsigned types map to ushort, uint, ulong
        DataType.UInt16 => typeof(ushort),
        DataType.UInt32 => typeof(uint),
        DataType.UInt64 => typeof(ulong),
        DataType.Float => typeof(float),
        DataType.Double => typeof(double),
        DataType.String => typeof(string),
        _ => throw new ArgumentOutOfRangeException(nameof(dataType), dataType, null)
    };
}
