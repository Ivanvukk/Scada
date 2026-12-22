using System.Text;
using System.Text.Json;

namespace Scada.ManagementService.Messaging;

/// <summary>
/// The parts of a discovery result message that the ManagementService stores.
/// </summary>
/// <param name="DeviceId">Id of the device the message names.</param>
/// <param name="ReportTime">UTC time at which the device service completed the discovery.</param>
/// <param name="Content">The body as text.</param>
internal sealed record DiscoveryResult(Guid DeviceId, DateTime ReportTime, string Content);

/// <summary>
/// Reads the key and Report time of a discovery result message body.
/// </summary>
// SDS-MD-07 — Body parsed with JsonDocument, deviceId and timestamp read
internal static class DiscoveryResultReader
{
    private const string DeviceIdMember = "deviceId";
    private const string TimestampMember = "timestamp";

    /// <summary>
    /// Reads <paramref name="body"/>.
    /// </summary>
    /// <param name="body">UTF-8 JSON body of the message.</param>
    /// <returns>The device id, the Report time in UTC, and the body text.</returns>
    /// <exception cref="JsonException">The body is no JSON object, or it has no <c>deviceId</c> or <c>timestamp</c>.</exception>
    /// <exception cref="InvalidOperationException">A member has the wrong JSON kind.</exception>
    /// <exception cref="FormatException">A member is not a GUID or not a date and time.</exception>
    public static DiscoveryResult Read(ReadOnlyMemory<byte> body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        // SDS-MD-08 — No deviceId or timestamp makes the message unreadable
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(DeviceIdMember, out var deviceId)
            || !root.TryGetProperty(TimestampMember, out var timestamp))
        {
            throw new JsonException("The discovery result message has no deviceId or no timestamp.");
        }

        return new DiscoveryResult(deviceId.GetGuid(), timestamp.GetDateTimeOffset().UtcDateTime, Encoding.UTF8.GetString(body.Span));
    }
}
