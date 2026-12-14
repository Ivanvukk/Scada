using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

/// <summary>
/// Runs against a real broker, for example the one in docker-compose.yml.
/// Set environment variable <c>RabbitMq__Uri</c> to its AMQP URI before running.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RabbitMqTagValuePublisherIntegrationTests
{
    private static Uri BrokerUri()
    {
        var uri = Environment.GetEnvironmentVariable("RabbitMq__Uri");
        Assert.False(string.IsNullOrEmpty(uri), "Set environment variable RabbitMq__Uri to run the integration tests.");
        return new Uri(uri);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "FDS-OPC-15.2")]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-95")]
    [Trait("Requirement", "SDS-OPC-96")]
    [Trait("Requirement", "SDS-OPC-97")]
    [Trait("Requirement", "SDS-OPC-102")]
    [Trait("Requirement", "SDS-OPC-196")]
    [Trait("Requirement", "SDS-OPC-299")]
    public async Task Confirmed_value_message_reaches_a_queue_bound_to_its_routing_key()
    {
        var uri = BrokerUri();
        var available = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var publisher = new RabbitMqTagValuePublisher(Options.Create(new RabbitMqOptions { Uri = uri }), TimeProvider.System,
            new ListLogger<RabbitMqTagValuePublisher>());
        publisher.BrokerAvailable += () => available.TrySetResult();
        await publisher.StartAsync(CancellationToken.None);
        try
        {
            await available.Task.WaitAsync(TimeSpan.FromSeconds(10));

            await using var connection = await new ConnectionFactory { Uri = uri }.CreateConnectionAsync();
            await using var channel = await connection.CreateChannelAsync();
            var queue = (await channel.QueueDeclareAsync()).QueueName;
            var message = new TagValueChanged(Guid.NewGuid(), 21.5, Quality.Good, new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));
            await channel.QueueBindAsync(queue, MessageContracts.TagValuesExchange, MessageContracts.TagValueRoutingKey(message.TagId));

            var confirmed = await publisher.PublishBatchAsync([message], CancellationToken.None);

            Assert.Equal(1, confirmed);
            var delivered = await channel.BasicGetAsync(queue, autoAck: true);
            Assert.NotNull(delivered);
            Assert.Equal("scada.tag-values", delivered.Exchange);
            Assert.Equal($"tag.{message.TagId}", delivered.RoutingKey);
            Assert.True(Guid.TryParse(delivered.BasicProperties.MessageId, out _));
            Assert.NotEqual(0, delivered.BasicProperties.Timestamp.UnixTime);
            using var json = JsonDocument.Parse(delivered.Body);
            Assert.Equal(message.TagId, json.RootElement.GetProperty("tagId").GetGuid());
            Assert.Equal(21.5, json.RootElement.GetProperty("value").GetDouble());
            Assert.Equal("2026-12-10T08:00:00Z", json.RootElement.GetProperty("timestamp").GetString());
        }
        finally
        {
            await publisher.StopAsync(CancellationToken.None);
        }
    }
}
