using System.Globalization;
using System.Text.Json;
using Opc.Ua;
using Opc.Ua.Client.ComplexTypes;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.Writing;

namespace Scada.OpcUaDeviceService.Calling;

/// <summary>
/// Converts the JSON inputs of a method call request to the input arguments of the method, in the shapes the service publishes.
/// </summary>
/// <param name="types">Encodeable types of the session, with the structure types the complex type system registered.</param>
/// <param name="typeTree">Type tree of the session.</param>
/// <param name="namespaceUris">Namespace table of the session.</param>
internal sealed class ArgumentConverter(IEncodeableTypeLookup types, ITypeTable typeTree, NamespaceTable namespaceUris)
{
    /// <summary>
    /// Reads the InputArguments property of a method and converts one JSON input per argument.
    /// </summary>
    /// <param name="views">View services of the session.</param>
    /// <param name="attributes">Attribute services of the session.</param>
    /// <param name="methodId">Method to call.</param>
    /// <param name="inputs">JSON inputs of the request, in argument order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The input arguments, or <c>null</c> when an input cannot be converted.</returns>
    // SDS-CMP-74 — Inputs converted by InputArguments DataType and ValueRank
    public async Task<Variant[]?> ConvertAsync(IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes, NodeId methodId,
        IReadOnlyList<JsonElement> inputs, CancellationToken cancellationToken)
    {
        var property = await NodeReader.ReadPropertyAsync(views, attributes, namespaceUris, methodId, BrowseNames.InputArguments, cancellationToken);
        ArrayOf<Argument> arguments = default;
        if (!property.IsNull && !property.TryGetStructure(out arguments) || arguments.Count != inputs.Count)
        {
            return null;
        }

        var converted = new Variant[inputs.Count];
        for (var i = 0; i < inputs.Count; i++)
        {
            var argument = arguments.Span[i];
            // SDS-CMP-142 — Unconvertible input, also top-level JSON null, fails
            if (await ConvertAsync(inputs[i], argument.DataType, argument.ValueRank, cancellationToken) is not { } value)
            {
                return null;
            }

            converted[i] = value;
        }

        return converted;
    }

    // SDS-CMP-74 — One value as scalar or one-dimensional array by ValueRank
    private async Task<Variant?> ConvertAsync(JsonElement input, NodeId dataType, int valueRank, CancellationToken cancellationToken)
    {
        var builtInType = TypeInfo.GetBuiltInType(dataType);
        if (builtInType == BuiltInType.Null)
        {
            builtInType = await TypeInfo.GetBuiltInTypeAsync(dataType, typeTree, cancellationToken);
        }

        var isArray = input.ValueKind == JsonValueKind.Array;
        var allowed = valueRank switch
        {
            ValueRanks.Scalar => !isArray,
            ValueRanks.OneDimension or ValueRanks.OneOrMoreDimensions => isArray,
            ValueRanks.ScalarOrOneDimension or ValueRanks.Any => true,
            _ => false
        };
        if (!allowed)
        {
            return null;
        }

        if (!isArray)
        {
            return await ConvertScalarAsync(input, dataType, builtInType, cancellationToken);
        }

        var elements = new List<Variant>(input.GetArrayLength());
        foreach (var element in input.EnumerateArray())
        {
            if (await ConvertScalarAsync(element, dataType, builtInType, cancellationToken) is not { } value)
            {
                return null;
            }

            elements.Add(value);
        }

        return ToArray(elements, builtInType);
    }

    // SDS-CMP-75 — Published shapes of numbers, value kinds, strings, and structures
    private async Task<Variant?> ConvertScalarAsync(JsonElement input, NodeId dataType, BuiltInType builtInType, CancellationToken cancellationToken)
    {
        // SDS-CMP-262 — Standard structure TimeZoneDataType, which is no IStructure
        if (dataType == DataTypeIds.TimeZoneDataType)
        {
            return ToTimeZone(input);
        }

        switch (builtInType)
        {
            case BuiltInType.Boolean or BuiltInType.Float or BuiltInType.Double or BuiltInType.String:
                return WriteValueConverter.TryConvert(input, builtInType, out var plain) is null ? (Variant?)plain : null;
            // SDS-CMP-75 — Enumeration, OptionSet, and MultiState objects give their value
            case >= BuiltInType.SByte and <= BuiltInType.UInt64:
                return WriteValueConverter.TryConvert(ValueOf(input), builtInType, out var integer) is null ? (Variant?)integer : null;
            case BuiltInType.Enumeration:
                return WriteValueConverter.TryConvert(ValueOf(input), BuiltInType.Int32, out var enumeration) is null ? (Variant?)enumeration : null;
            case BuiltInType.DateTime when input.ValueKind == JsonValueKind.String
                && DateTime.TryParse(input.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time):
                return Variant.From(DateTimeUtc.From(time));
            // SDS-CMP-75 — Byte string as the published Base64 string
            case BuiltInType.ByteString when input.ValueKind == JsonValueKind.String && ByteString.TryFromBase64(input.GetString()!, out var bytes):
                return Variant.From(bytes);
            case BuiltInType.LocalizedText when input.ValueKind == JsonValueKind.String:
                return Variant.From(new LocalizedText(input.GetString()));
            case BuiltInType.ExtensionObject when input.ValueKind == JsonValueKind.Object:
                return await ToStructureAsync(input, dataType, cancellationToken) is { } structure ? (Variant?)Variant.From(structure) : null;
            default:
                return null;
        }
    }

    // SDS-CMP-262 — Offset in minutes and DaylightSavingInOffset, both required
    private static Variant? ToTimeZone(JsonElement input)
        => input.ValueKind == JsonValueKind.Object
            && input.TryGetProperty(nameof(TimeZoneDataType.Offset), out var offset)
            && offset.ValueKind == JsonValueKind.Number
            && offset.TryGetInt16(out var minutes)
            && input.TryGetProperty(nameof(TimeZoneDataType.DaylightSavingInOffset), out var daylight)
            && daylight.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? (Variant?)Variant.From(new ExtensionObject(new TimeZoneDataType { Offset = minutes, DaylightSavingInOffset = daylight.GetBoolean() }, false))
                : null;

    // SDS-CMP-75 — The value member of an Enumeration, OptionSet, or MultiState object
    private static JsonElement ValueOf(JsonElement input)
        => input.ValueKind == JsonValueKind.Object && input.TryGetProperty("value", out var value) ? value : input;

    // SDS-CMP-76, SDS-CMP-260 — Structure as ExtensionObject of the registered IEncodeable type
    private async Task<ExtensionObject?> ToStructureAsync(JsonElement input, NodeId dataType, CancellationToken cancellationToken)
    {
        if (!types.TryGetEncodeableType(NodeId.ToExpandedNodeId(dataType, namespaceUris), out var type) || type.CreateInstance() is not IStructure structure)
        {
            return null;
        }

        var fields = structure.GetFields();
        for (var i = 0; i < fields.Count; i++)
        {
            if (fields[i] is not ComplexTypePropertyInfo field || !input.TryGetProperty(field.Name, out var member))
            {
                return null;
            }

            // SDS-CMP-75, SDS-CMP-141 — Null member keeps the field default
            if (member.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            var fieldType = ExpandedNodeId.ToNodeId(field.GetDataTypeId(namespaceUris), namespaceUris);
            if (await ConvertAsync(member, fieldType, field.ValueRank, cancellationToken) is not { } value || !TrySet(structure, i, value))
            {
                return null;
            }
        }

        return new ExtensionObject((IEncodeable)structure, false);
    }

    // SDS-CMP-76 — A field value the structure type does not take fails
    private static bool TrySet(IStructure structure, int index, Variant value)
    {
        try
        {
            structure[index] = value;
            return true;
        }
        catch (Exception ex) when (ex is InvalidCastException or ArgumentException or ServiceResultException)
        {
            return false;
        }
    }

    // SDS-CMP-74 — Typed one-dimensional array of the converted elements
    private static Variant? ToArray(List<Variant> elements, BuiltInType builtInType) => builtInType switch
    {
        BuiltInType.Boolean => (Variant?)Variant.From(Elements<bool>(elements)),
        BuiltInType.SByte => Variant.From(Elements<sbyte>(elements)),
        BuiltInType.Byte => Variant.From(Elements<byte>(elements)),
        BuiltInType.Int16 => Variant.From(Elements<short>(elements)),
        BuiltInType.UInt16 => Variant.From(Elements<ushort>(elements)),
        BuiltInType.Int32 or BuiltInType.Enumeration => Variant.From(Elements<int>(elements)),
        BuiltInType.UInt32 => Variant.From(Elements<uint>(elements)),
        BuiltInType.Int64 => Variant.From(Elements<long>(elements)),
        BuiltInType.UInt64 => Variant.From(Elements<ulong>(elements)),
        BuiltInType.Float => Variant.From(Elements<float>(elements)),
        BuiltInType.Double => Variant.From(Elements<double>(elements)),
        BuiltInType.String => Variant.From(Elements<string>(elements)),
        BuiltInType.DateTime => Variant.From(Elements<DateTimeUtc>(elements)),
        BuiltInType.ByteString => Variant.From(Elements<ByteString>(elements)),
        BuiltInType.LocalizedText => Variant.From(Elements<LocalizedText>(elements)),
        BuiltInType.ExtensionObject => Variant.From(Elements<ExtensionObject>(elements)),
        _ => null
    };

    private static ArrayOf<T> Elements<T>(List<Variant> elements)
    {
        var values = new T[elements.Count];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (T)elements[i].AsBoxedObject()!;
        }

        return values;
    }
}
