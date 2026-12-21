namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Standard OPC UA value kinds whose converter replaces the data type conversion of a tag.
/// </summary>
// SDS-CMP-56 — Converters chosen from DataType and VariableType
internal enum ValueKindType
{
    /// <summary>Data type with an EnumDefinition.</summary>
    Enumeration,

    /// <summary>Variable of OptionSetType, or data type with an OptionSet EnumDefinition.</summary>
    OptionSet,

    /// <summary>Variable of MultiStateValueDiscreteType.</summary>
    MultiState,

    /// <summary>Data type Duration.</summary>
    Duration,

    /// <summary>Data type Image or one of its subtypes.</summary>
    Image
}

/// <summary>
/// The value kind converter of one tag, with the names it needs, read once when the tag is added.
/// </summary>
/// <param name="Type">Converter to use.</param>
/// <param name="Names">Name per integer for Enumeration and MultiState, name per bit index for OptionSet, empty otherwise.</param>
// SDS-CMP-56, SDS-CMP-47, SDS-CMP-50 — Converter and names kept with the tag
internal sealed record ValueKind(ValueKindType Type, IReadOnlyDictionary<long, string> Names);
