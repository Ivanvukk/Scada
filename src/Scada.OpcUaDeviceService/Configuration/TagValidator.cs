using Scada.Domain.Tags;

namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// Checks the rules a tag must meet before it can be monitored.
/// </summary>
// SDS-OPC-360 — Tag rules moved out of the connection
internal static class TagValidator
{
    /// <summary>
    /// Returns why a tag cannot be monitored, or <c>null</c> when it is valid.
    /// </summary>
    /// <param name="tag">Active tag.</param>
    /// <returns>The reason, or <c>null</c>.</returns>
    // SDS-OPC-360 — Scan rate, deadband, and range rules
    internal static string? Validate(Tag tag)
    {
        // SDS-OPC-15 — Scan rate above 0 and deadband not negative
        if (tag.ScanRate <= 0)
        {
            return "ScanRate must be greater than 0.";
        }

        if (tag.Deadband < 0)
        {
            return "Deadband must not be negative.";
        }

        // SDS-OPC-170 — All four range limits or none
        var limits = (tag.RawMin.HasValue ? 1 : 0) + (tag.RawMax.HasValue ? 1 : 0)
            + (tag.ScaledMin.HasValue ? 1 : 0) + (tag.ScaledMax.HasValue ? 1 : 0);
        if (limits is > 0 and < 4)
        {
            return "RawMin, RawMax, ScaledMin, and ScaledMax must be set together.";
        }

        // SDS-OPC-169 — RawMin must differ from RawMax
        if (tag.RawMin is { } rawMin && tag.RawMax is { } rawMax && rawMin.Equals(rawMax))
        {
            return "RawMin must differ from RawMax.";
        }

        return null;
    }
}
