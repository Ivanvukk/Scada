using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Suppresses value changes smaller than the tag's deadband.
/// A change is always passed when the quality changes or the value is not numeric.
/// </summary>
public sealed class DeadbandFilter
{
    private readonly ConcurrentDictionary<Guid, (object? Value, Quality Quality)> _lastSent = new();

    /// <summary>
    /// Checks whether a new value should be sent and remembers it if so.
    /// </summary>
    /// <param name="tag">Tag the value belongs to.</param>
    /// <param name="value">New value, converted to the tag's data type and not scaled.</param>
    /// <param name="quality">Quality of the new value.</param>
    /// <returns><c>true</c> if the value should be sent.</returns>
    public bool ShouldSend(Tag tag, object? value, Quality quality)
    {
        // SDS-OPC-82, SDS-OPC-83, SDS-OPC-84 — Suppress only unchanged values with unchanged quality
        if (_lastSent.TryGetValue(tag.Id, out var last)
            && last.Quality == quality
            && IsUnchanged(tag.Deadband, last.Value, value))
        {
            return false;
        }

        // SDS-OPC-86 — Record passed value before broker confirmation
        _lastSent[tag.Id] = (value, quality);

        return true;
    }

    /// <summary>
    /// Forgets all remembered values, so the next value of every tag is sent.
    /// </summary>
    // SDS-OPC-69 — Clear last published values on reconnect
    public void Reset() => _lastSent.Clear();

    // SDS-OPC-83, SDS-OPC-85 — Equal values suppressed, differing non-numeric values pass
    private static bool IsUnchanged(double deadband, object? previous, object? current)
        => AreEqual(previous, current) || IsWithinDeadband(deadband, previous, current);

    // SDS-OPC-83, SDS-OPC-327 — A JsonNode is compared as a whole with DeepEquals
    private static bool AreEqual(object? previous, object? current)
        => previous is JsonNode || current is JsonNode
            ? JsonNode.DeepEquals(previous as JsonNode, current as JsonNode)
            : Equals(previous, current);

    // SDS-OPC-82 — Numeric change below deadband is suppressed
    private static bool IsWithinDeadband(double deadband, object? previous, object? current)
        => TryToDouble(previous, out var a)
            && TryToDouble(current, out var b)
            && Math.Abs(b - a) < deadband;

    // SDS-OPC-85 — Only CLR numeric types count as numeric
    private static bool TryToDouble(object? value, out double result)
    {
        switch (value)
        {
            case sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal:
                result = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
                return true;
            default:
                result = 0;
                return false;
        }
    }
}
