using System.Text.Json.Nodes;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Pure value processing of one server value: quality, timestamp, conversion, and scaling.
/// </summary>
// SDS-OPC-362, SDS-OPC-364 — Value processing moved out of the pipeline
internal static class TagValueProcessor
{
    /// <summary>
    /// Derives the quality and timestamp of a server value, converts it to the tag's data type, and scales it.
    /// </summary>
    /// <param name="tag">Tag the value belongs to.</param>
    /// <param name="value">Value as received from the server.</param>
    /// <param name="publishTime">Publish time of the notification, used when the value has no source timestamp.</param>
    /// <param name="kind">EUROMAP 77 converter of the tag, or <c>null</c>.</param>
    /// <returns>The converted and scaled value with its quality and timestamp.</returns>
    // SDS-OPC-362 — Quality, timestamp, conversion, and scaling of one value
    internal static Evaluation Evaluate(Tag tag, DataValue value, DateTime publishTime, ValueKind? kind = null)
    {
        var quality = OpcUaMapper.ToQuality(value.StatusCode);
        // SDS-OPC-79, SDS-OPC-98 — Source timestamp or publish time, in UTC
        var timestamp = ToUtc(value.SourceTimestamp.IsNull ? publishTime : value.SourceTimestamp.ToDateTime());
        var structureNotConvertible = false;

        // SDS-OPC-90 — Conversion failure becomes Bad with no value
        // SDS-EMAP-41 — EUROMAP 77 converter when the tag has a value kind
        if (!TagValueConverter.TryConvert(value.WrappedValue, tag.DataType, kind, out var converted))
        {
            converted = null;
            quality = Quality.Bad;
            // SDS-OPC-347 — Flag an unconvertible structure for the pipeline's Warning
            structureNotConvertible = TagValueConverter.ContainsStructure(value.WrappedValue);
        }

        // SDS-OPC-326 — JSON value with a configured range is a conversion failure
        if (converted is JsonNode && (tag.RawMin.HasValue || tag.RawMax.HasValue || tag.ScaledMin.HasValue || tag.ScaledMax.HasValue))
        {
            converted = null;
            quality = Quality.Bad;
        }

        // SDS-OPC-255 — Non-finite scaled value is a conversion failure
        if (!TryScale(tag, converted, out var scaled))
        {
            converted = null;
            scaled = null;
            quality = Quality.Bad;
        }

        return new Evaluation(converted, scaled, quality, timestamp, structureNotConvertible);
    }

    /// <summary>
    /// Scales a numeric value with the tag's range and passes any other value unchanged.
    /// </summary>
    /// <param name="tag">Tag that holds the range.</param>
    /// <param name="value">Converted value.</param>
    /// <param name="scaled">Scaled value, or <paramref name="value"/> when it is not scaled.</param>
    /// <returns><c>false</c> for a non-finite scaled value.</returns>
    // SDS-OPC-91, SDS-OPC-255, SDS-OPC-364, SDS-OPC-366 — Scale numeric values, false for a non-finite result
    internal static bool TryScale(Tag tag, object? value, out object? scaled)
    {
        scaled = value;
        if (NumericValue.TryToDouble(value, out var raw) && LinearScaler.TryScale(tag, raw, out var result))
        {
            scaled = result;
            return double.IsFinite(result);
        }

        return true;
    }

    /// <summary>
    /// Converts a timestamp of any kind to UTC, treating an unspecified kind as UTC.
    /// </summary>
    /// <param name="timestamp">Timestamp to convert.</param>
    /// <returns>The timestamp in UTC.</returns>
    // SDS-OPC-98, SDS-OPC-364 — Convert any timestamp kind to UTC
    internal static DateTime ToUtc(DateTime timestamp) => timestamp.Kind switch
    {
        DateTimeKind.Utc => timestamp,
        DateTimeKind.Local => timestamp.ToUniversalTime(),
        _ => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)
    };

    /// <summary>
    /// Result of <see cref="Evaluate"/>.
    /// </summary>
    /// <param name="Value">Converted value, not scaled, or <c>null</c> on a conversion failure.</param>
    /// <param name="ScaledValue">Scaled value to publish, or <c>null</c> on a conversion failure.</param>
    /// <param name="Quality">Quality of the value.</param>
    /// <param name="Timestamp">UTC timestamp of the value.</param>
    /// <param name="StructureNotConvertible"><c>true</c> when the value held a structure that could not be converted.</param>
    // SDS-OPC-362 — Converted and scaled value, quality, timestamp, structure flag
    internal readonly record struct Evaluation(object? Value, object? ScaledValue, Quality Quality, DateTime Timestamp, bool StructureNotConvertible);
}
