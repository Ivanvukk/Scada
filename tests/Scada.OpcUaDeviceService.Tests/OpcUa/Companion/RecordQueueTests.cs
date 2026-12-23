using Scada.EventStore;
using Scada.OpcUaDeviceService.OpcUa.Companion;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Companion;

/// <summary>
/// The shared record queue under the event and alarm queues. Behaviour is covered by EventQueueTests and AlarmQueueTests.
/// </summary>
public sealed class RecordQueueTests
{
    [Fact]
    [Trait("Requirement", "FDS-CMP-05.16")]
    [Trait("Requirement", "FDS-CMP-06.12")]
    [Trait("Requirement", "SDS-CMP-202")]
    [Trait("Requirement", "SDS-CMP-204")]
    [Trait("Requirement", "SDS-CMP-205")]
    public void Event_and_alarm_queues_derive_from_the_record_queue_with_10000_records_each()
    {
        Assert.True(typeof(EventQueue).IsSubclassOf(typeof(RecordQueue<EventRecord>)));
        Assert.True(typeof(AlarmQueue).IsSubclassOf(typeof(RecordQueue<AlarmRecord>)));
        Assert.Equal(10_000, EventQueue.Capacity);
        Assert.Equal(10_000, AlarmQueue.Capacity);
    }
}
