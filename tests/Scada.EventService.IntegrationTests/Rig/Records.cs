using Scada.EventStore;

namespace Scada.EventService.IntegrationTests.Rig;

/// <summary>
/// Builds event records for the tests.
/// </summary>
internal static class Records
{
    /// <summary>A device event of <paramref name="deviceId"/> at <paramref name="deviceTime"/>, with every optional field set.</summary>
    public static EventRecord Event(Guid deviceId, DateTimeOffset deviceTime, string? eventId = null, string message = "Door open")
        => new(
            deviceId,
            EventKind.Device,
            eventId ?? Convert.ToBase64String(Guid.NewGuid().ToByteArray()),
            "nsu=http://opcfoundation.org/UA/;i=2041",
            "BaseEventType",
            deviceTime,
            500,
            message,
            "Machine",
            null,
            false);
}
