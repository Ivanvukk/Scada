using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Scales a raw value linearly from the tag's raw range to its scaled range.
/// </summary>
public static class LinearScaler
{
    /// <summary>
    /// Scales a raw value when the tag has all four range limits set.
    /// </summary>
    /// <param name="tag">Tag that holds the raw and scaled ranges.</param>
    /// <param name="raw">Raw value.</param>
    /// <param name="scaled">Scaled value, or <paramref name="raw"/> when the tag has no complete range.</param>
    /// <returns><c>true</c> if the value was scaled.</returns>
    public static bool TryScale(Tag tag, double raw, out double scaled)
    {
        // SDS-OPC-93 — Scale only when all four ranges are set
        if (tag is not { RawMin: { } rawMin, RawMax: { } rawMax, ScaledMin: { } scaledMin, ScaledMax: { } scaledMax })
        {
            scaled = raw;
            return false;
        }

        // SDS-OPC-92, SDS-OPC-171 — Linear formula as double, dividing before multiplying, no clamping
        scaled = scaledMin + (raw - rawMin) * ((scaledMax - scaledMin) / (rawMax - rawMin));
        return true;
    }
}
