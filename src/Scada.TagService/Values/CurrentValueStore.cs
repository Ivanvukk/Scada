using System.Collections.Concurrent;

namespace Scada.TagService.Values;

/// <summary>
/// The current value of each tag, in memory only, so a restart discards every value.
/// </summary>
// SDS-TWT-10 — In-memory current values keyed by tagId
internal sealed class CurrentValueStore
{
    private readonly ConcurrentDictionary<Guid, TagValueMessage> _values = new();

    /// <summary>Keeps <paramref name="message"/> as the current value of its tag.</summary>
    /// <param name="message">The received tag value message.</param>
    // SDS-TWT-11 — Overwrite the entry with each new message
    public void Set(TagValueMessage message) => _values[message.TagId] = message;

    /// <summary>Returns the current value of a tag, if one was received.</summary>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="message">The current value, or <c>null</c>.</param>
    /// <returns><c>true</c> if the store holds a value for the tag.</returns>
    public bool TryGet(Guid tagId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TagValueMessage? message) =>
        _values.TryGetValue(tagId, out message);
}
