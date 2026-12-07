using System.Collections.Concurrent;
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
    /// <param name="value">New value.</param>
    /// <param name="quality">Quality of the new value.</param>
    /// <returns><c>true</c> if the value should be sent.</returns>
    public bool ShouldSend(Tag tag, object? value, Quality quality)
    {
        if (_lastSent.TryGetValue(tag.Id, out var last)
            && last.Quality == quality
            && IsWithinDeadband(tag.Deadband, last.Value, value))
        {
            return false;
        }

        _lastSent[tag.Id] = (value, quality);
        return true;
    }

    /// <summary>
    /// Forgets all remembered values, so the next value of every tag is sent.
    /// </summary>
    public void Reset() => _lastSent.Clear();

    private static bool IsWithinDeadband(double deadband, object? previous, object? current)
    {
        if (Equals(previous, current))
        {
            return true;
        }

        if (deadband <= 0 || !TryToDouble(previous, out var a) || !TryToDouble(current, out var b))
        {
            return false;
        }

        return Math.Abs(b - a) < deadband;
    }

    private static bool TryToDouble(object? value, out double result)
    {
        switch (value)
        {
            case sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal:
                result = Convert.ToDouble(value);
                return true;
            default:
                result = 0;
                return false;
        }
    }
}
