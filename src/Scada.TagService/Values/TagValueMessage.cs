using System.Text.Json;

namespace Scada.TagService.Values;

/// <summary>
/// The TagService's copy of the tag value message a device service publishes on <c>scada.tag-values</c>.
/// </summary>
/// <param name="TagId">Id of the tag.</param>
/// <param name="Value">Value as received, kept as JSON.</param>
/// <param name="Quality">Quality as its integer wire value, 1 for Bad.</param>
/// <param name="Timestamp">Device timestamp of the value.</param>
// SDS-TWT-08, SDS-TWT-10 — Message body: tagId, value, quality, timestamp
internal sealed record TagValueMessage(Guid TagId, JsonElement Value, int Quality, DateTime Timestamp);
