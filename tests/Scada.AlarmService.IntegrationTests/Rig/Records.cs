using Scada.EventStore;

namespace Scada.AlarmService.IntegrationTests.Rig;

/// <summary>
/// Builds alarm change records for the tests.
/// </summary>
internal static class Records
{
    /// <summary>A device alarm change of <paramref name="deviceId"/> and <paramref name="conditionId"/> at <paramref name="deviceTime"/>.</summary>
    public static AlarmRecord Alarm(Guid deviceId, string conditionId, DateTimeOffset deviceTime, bool active = true, string? eventId = null, string message = "Overheat")
        => new(
            deviceId,
            EventKind.Device,
            eventId ?? Convert.ToBase64String(Guid.NewGuid().ToByteArray()),
            "nsu=http://opcfoundation.org/UA/;i=2915",
            "AlarmConditionType",
            deviceTime,
            700,
            message,
            "Heater",
            conditionId,
            active);
}
