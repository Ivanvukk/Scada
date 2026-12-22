using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class EventMessagePublisherTests
{
    private static readonly Guid DeviceId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.3")]
    [Trait("Requirement", "SDS-CMP-126")]
    public void Events_go_to_durable_topic_exchange_scada_device_events_with_routing_key_device_id()
    {
        Assert.Equal("scada.device-events", MessageContracts.DeviceEventsExchange);
        Assert.Equal("topic", MessageContracts.DeviceEventsExchangeType);
        Assert.True(MessageContracts.DeviceEventsExchangeDurable);
        Assert.Equal("device.0f8fad5b-d9cb-469f-a165-70867728950e", MessageContracts.DeviceEventsRoutingKey(DeviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.7")]
    [Trait("Requirement", "SDS-CMP-66")]
    public void Events_are_published_transient_with_delivery_mode_1()
    {
        // The publisher sends every message with these properties, as the tag value publisher does.
        var properties = MessageContracts.TransientJson(DateTimeOffset.UnixEpoch);

        Assert.Equal(1, (int)properties.DeliveryMode);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.7")]
    [Trait("Requirement", "SDS-CMP-66")]
    public async Task Event_is_dropped_without_error_while_the_broker_connection_is_not_open()
    {
        var log = new ListLogger<EventMessagePublisher>();
        using var publisher = new EventMessagePublisher(Options.Create(new RabbitMqOptions()), TimeProvider.System, log);
        var message = new EventMessage(DeviceId, "IMM_1", "AA==", "i=2041", "BaseEventType", DateTime.UnixEpoch, 500, null, null, null);

        // No broker connection was ever opened: the event is dropped, not published, kept, or thrown.
        var publish = publisher.PublishAsync(message, CancellationToken.None);

        Assert.True(publish.IsCompletedSuccessfully);
        await publish;
        Assert.Equal(0, log.Count(LogLevel.Error));
    }
}
