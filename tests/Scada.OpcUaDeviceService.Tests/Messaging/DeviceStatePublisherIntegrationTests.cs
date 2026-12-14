using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

/// <summary>
/// Runs against a real broker, for example the one in docker-compose.yml.
/// Set environment variable <c>RabbitMq__Uri</c> to its AMQP URI before running.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DeviceStatePublisherIntegrationTests
{
    private static Uri BrokerUri()
    {
        var uri = Environment.GetEnvironmentVariable("RabbitMq__Uri");
        Assert.False(string.IsNullOrEmpty(uri), "Set environment variable RabbitMq__Uri to run the integration tests.");
        return new Uri(uri);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-18.2")]
    [Trait("Requirement", "FDS-OPC-18.3")]
    [Trait("Requirement", "SDS-OPC-131")]
    [Trait("Requirement", "SDS-OPC-132")]
    [Trait("Requirement", "SDS-OPC-244")]
    [Trait("Requirement", "SDS-OPC-271")]
    [Trait("Requirement", "SDS-OPC-272")]
    [Trait("Requirement", "SDS-OPC-299")]
    public async Task State_message_reaches_a_queue_bound_to_device_id_transient_with_message_id_and_timestamp()
    {
        var uri = BrokerUri();
        var deviceId = Guid.NewGuid();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Device:Id"] = deviceId.ToString() })
            .Build();
        using var publisher = new DeviceStatePublisher(Options.Create(new RabbitMqOptions { Uri = uri }), configuration, TimeProvider.System,
            new ListLogger<DeviceStatePublisher>());

        await using var connection = await new ConnectionFactory { Uri = uri }.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        // Same arguments as the publisher, so a mismatch in type or durability fails here with PRECONDITION_FAILED.
        await channel.ExchangeDeclareAsync(MessageContracts.DeviceStateExchange, "topic", durable: true, autoDelete: false);
        var queue = (await channel.QueueDeclareAsync()).QueueName;
        await channel.QueueBindAsync(queue, MessageContracts.DeviceStateExchange, $"device.{deviceId}");

        var before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        await publisher.StartAsync(CancellationToken.None);
        try
        {
            publisher.Report(DeviceState.Connected);

            // The heartbeat repeats the state every 500 ms, so a message arrives once the publisher has connected.
            BasicGetResult? delivered = null;
            var watch = Stopwatch.StartNew();
            while (delivered is null && watch.Elapsed < TimeSpan.FromSeconds(10))
            {
                delivered = await channel.BasicGetAsync(queue, autoAck: true);
                if (delivered is null)
                {
                    await Task.Delay(100);
                }
            }

            Assert.NotNull(delivered);
            Assert.Equal("scada.device-state", delivered.Exchange);
            Assert.Equal($"device.{deviceId}", delivered.RoutingKey);
            Assert.Equal(DeliveryModes.Transient, delivered.BasicProperties.DeliveryMode);
            Assert.Equal("application/json", delivered.BasicProperties.ContentType);
            Assert.True(Guid.TryParse(delivered.BasicProperties.MessageId, out _));
            Assert.InRange(delivered.BasicProperties.Timestamp.UnixTime, before, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            using var json = JsonDocument.Parse(delivered.Body);
            Assert.Equal(deviceId, json.RootElement.GetProperty("deviceId").GetGuid());
            Assert.Equal((int)DeviceState.Connected, json.RootElement.GetProperty("state").GetInt32());
            Assert.False(json.RootElement.GetProperty("configurationOutdated").GetBoolean());
        }
        finally
        {
            await publisher.StopAsync(CancellationToken.None);
        }
    }
}
