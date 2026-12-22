using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class RabbitMqTagValuePublisherTests
{
    private static TagValueChanged Message(int i)
        => new(Guid.NewGuid(), i, Quality.Good, new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.6")]
    [Trait("Requirement", "SDS-OPC-198")]
    [Trait("Requirement", "FDS-OPC-20.2")]
    [Trait("Requirement", "SDS-OPC-141")]
    public async Task Failure_of_one_message_does_not_stop_the_other_messages_of_the_batch()
    {
        var messages = Enumerable.Range(0, 4).Select(Message).ToList();
        var attempted = new List<TagValueChanged>();
        var logger = new ListLogger<RabbitMqTagValuePublisher>();

        var confirmed = await RabbitMqTagValuePublisher.PublishEachAsync(messages, (message, _) =>
        {
            attempted.Add(message);
            return message == messages[1] ? throw new InvalidOperationException("publish failed")
                : message == messages[2] ? ValueTask.FromException(new IOException("nack"))
                : ValueTask.CompletedTask;
        }, logger, "PLC_1", CancellationToken.None);

        Assert.Equal(2, confirmed);
        Assert.Equal(messages, attempted);
        Assert.Equal(2, logger.Count(LogLevel.Error));
        Assert.All(logger.Entries, e => Assert.Contains("PLC_1", e.Message));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.4")]
    [Trait("Requirement", "FDS-OPC-22.8")]
    [Trait("Requirement", "SDS-OPC-101")]
    [Trait("Requirement", "SDS-OPC-156")]
    public async Task Every_message_is_published_before_the_confirmations_are_awaited()
    {
        var messages = Enumerable.Range(0, 3).Select(Message).ToList();
        var confirmations = messages.Select(_ => new TaskCompletionSource()).ToList();
        var published = 0;

        var batch = RabbitMqTagValuePublisher.PublishEachAsync(messages, (message, _) =>
        {
            published++;
            return new ValueTask(confirmations[messages.IndexOf(message)].Task);
        }, NullLogger.Instance, "PLC_1", CancellationToken.None);

        Assert.Equal(3, published);
        Assert.False(batch.IsCompleted);
        confirmations.ForEach(c => c.SetResult());
        Assert.Equal(3, await batch);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.6")]
    [Trait("Requirement", "FDS-OPC-20.2")]
    [Trait("Requirement", "SDS-OPC-105")]
    public async Task Messages_are_dropped_while_the_broker_connection_is_closed_and_only_shutdown_logs_the_error()
    {
        var logger = new ListLogger<RabbitMqTagValuePublisher>();
        using var publisher = new RabbitMqTagValuePublisher(Options.Create(new RabbitMqOptions()), TimeProvider.System, logger);

        var first = await publisher.PublishBatchAsync([Message(1), Message(2)], CancellationToken.None);
        var second = await publisher.PublishPriorityBatchAsync([Message(3)], CancellationToken.None);

        Assert.Equal(0, first + second);
        Assert.Equal(0, logger.Count(LogLevel.Error));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-195")]
    public async Task Unreachable_broker_at_start_is_retried_every_5000_ms()
    {
        var time = new SignalingTimeProvider();
        var logger = new ListLogger<RabbitMqTagValuePublisher>();
        // Port 1 on the loopback address refuses connections at once.
        var options = Options.Create(new RabbitMqOptions { Uri = new Uri("amqp://127.0.0.1:1/") });
        using var publisher = new RabbitMqTagValuePublisher(options, time, logger);

        await publisher.StartAsync(CancellationToken.None);
        try
        {
            await logger.NextAsync(LogLevel.Error);
            Assert.Equal(TimeSpan.FromMilliseconds(5000), await time.NextTimerAsync());

            time.Fake.Advance(TimeSpan.FromMilliseconds(4999));
            Assert.Equal(1, logger.Count(LogLevel.Error));
            time.Fake.Advance(TimeSpan.FromMilliseconds(1));

            await logger.NextAsync(LogLevel.Error);
            Assert.Equal(TimeSpan.FromMilliseconds(5000), await time.NextTimerAsync());
        }
        finally
        {
            await publisher.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "SDS-OPC-96")]
    public void Value_messages_go_to_topic_exchange_scada_tag_values_with_routing_key_tag_id()
    {
        var tagId = Guid.Parse("6f1c2a52-4f43-4a4e-9a55-0c3f0b8a1d11");

        Assert.Equal("scada.tag-values", MessageContracts.TagValuesExchange);
        Assert.Equal(RabbitMQ.Client.ExchangeType.Topic, MessageContracts.TagValuesExchangeType);
        Assert.Equal("tag.6f1c2a52-4f43-4a4e-9a55-0c3f0b8a1d11", MessageContracts.TagValueRoutingKey(tagId));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.2")]
    [Trait("Requirement", "FDS-OPC-15.3")]
    [Trait("Requirement", "SDS-OPC-97")]
    [Trait("Requirement", "SDS-OPC-243")]
    public void Message_body_is_json_with_tag_id_value_quality_and_utc_timestamp()
    {
        var tagId = Guid.NewGuid();
        var message = new TagValueChanged(tagId, 12.5, Quality.Uncertain, new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));

        using var json = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(message, MessageSerializer.Options));

        var root = json.RootElement;
        Assert.Equal(["tagId", "value", "quality", "timestamp"], root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(tagId, root.GetProperty("tagId").GetGuid());
        Assert.Equal(12.5, root.GetProperty("value").GetDouble());
        Assert.Equal((int)Quality.Uncertain, root.GetProperty("quality").GetInt32());
        Assert.Equal("2026-12-10T08:00:00Z", root.GetProperty("timestamp").GetString());
    }

    [Theory]
    [InlineData(Quality.Good, 0)]
    [InlineData(Quality.Bad, 1)]
    [InlineData(Quality.Uncertain, 2)]
    [Trait("Requirement", "FDS-OPC-15.2")]
    [Trait("Requirement", "SDS-OPC-97")]
    [Trait("Requirement", "SDS-OPC-243")]
    public void Quality_is_written_as_its_integer_value(Quality quality, int expected)
    {
        var message = new TagValueChanged(Guid.NewGuid(), null, quality, new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));

        using var json = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(message, MessageSerializer.Options));

        var property = json.RootElement.GetProperty("quality");
        Assert.Equal(JsonValueKind.Number, property.ValueKind);
        Assert.Equal(expected, property.GetInt32());
    }

    [Fact]
    [Trait("Requirement", "SDS-OPC-97")]
    public void Serializer_options_have_no_string_enum_converter_and_write_every_enum_as_a_number()
    {
        Assert.DoesNotContain(MessageSerializer.Options.Converters, c => c is JsonStringEnumConverter);
        Assert.Equal("4", JsonSerializer.Serialize(DeviceState.Faulted, MessageSerializer.Options));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.9")]
    [Trait("Requirement", "FDS-OPC-20.2")]
    [Trait("Requirement", "SDS-OPC-105")]
    [Trait("Requirement", "SDS-OPC-236")]
    public async Task Connection_shutdown_raises_broker_unavailable_and_logs_one_error()
    {
        var logger = new ListLogger<RabbitMqTagValuePublisher>();
        using var publisher = new RabbitMqTagValuePublisher(Options.Create(new RabbitMqOptions()), TimeProvider.System, logger);
        var raised = 0;
        publisher.BrokerUnavailable += () => raised++;

        await publisher.OnConnectionShutdownAsync(this, new ShutdownEventArgs(ShutdownInitiator.Peer, 320, "closed"));
        await publisher.PublishBatchAsync([Message(1)], CancellationToken.None);

        Assert.Equal(1, raised);
        Assert.Equal(1, logger.Count(LogLevel.Error));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "SDS-OPC-247")]
    public void Broker_uri_defaults_to_localhost_5672()
        => Assert.Equal(new Uri("amqp://localhost:5672/"), new RabbitMqOptions().Uri);

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Development.json")]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "SDS-OPC-248")]
    public void Appsettings_files_hold_no_broker_uri(string file)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file)));

        Assert.False(json.RootElement.TryGetProperty(RabbitMqOptions.SectionName, out _));
    }
}
