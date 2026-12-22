using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class ManagementMessageConsumerTests
{
    [Theory]
    [InlineData("DeviceConfigurationChanged", DeviceCommand.DeviceConfig)]
    [InlineData("TagConfigurationChanged", DeviceCommand.TagConfig)]
    [InlineData("StartDevice", DeviceCommand.Start)]
    [InlineData("StopDevice", DeviceCommand.Stop)]
    [Trait("Requirement", "FDS-OPC-05.1")]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-05.8")]
    [Trait("Requirement", "SDS-OPC-29")]
    [Trait("Requirement", "SDS-OPC-30")]
    [Trait("Requirement", "SDS-OPC-273")]
    public void Each_management_message_becomes_one_device_command_for_the_worker(string messageType, DeviceCommand expected)
    {
        var commands = Channel.CreateUnbounded<DeviceCommand>();
        var consumer = new ManagementMessageConsumer(Options.Create(new RabbitMqOptions()), new ConfigurationBuilder().Build(), commands,
            TimeProvider.System, new ListLogger<ManagementMessageConsumer>());

        Assert.True(consumer.TryAccept(messageType));

        Assert.True(commands.Reader.TryRead(out var command));
        Assert.Equal(expected, command);
    }

    [Fact]
    [Trait("Requirement", "SDS-OPC-30")]
    public void Unknown_message_type_writes_no_command()
    {
        var commands = Channel.CreateUnbounded<DeviceCommand>();
        var consumer = new ManagementMessageConsumer(Options.Create(new RabbitMqOptions()), new ConfigurationBuilder().Build(), commands,
            TimeProvider.System, new ListLogger<ManagementMessageConsumer>());

        Assert.False(consumer.TryAccept("reboot"));
        Assert.False(commands.Reader.TryRead(out _));
    }

    [Fact]
    [Trait("Requirement", "SDS-OPC-29")]
    public void Device_queue_is_scada_device_followed_by_the_device_id()
    {
        var id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

        Assert.Equal("scada.device.0f8fad5b-d9cb-469f-a165-70867728950e", BrokerContracts.DeviceQueue(id));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.1")]
    [Trait("Requirement", "FDS-OPC-05.8")]
    [Trait("Requirement", "SDS-OPC-274")]
    public void Command_queue_is_declared_durable()
    {
        Assert.True(MessageContracts.DeviceQueueDurable);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.1")]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "SDS-OPC-273")]
    public void Command_body_carries_only_the_device_id()
    {
        var id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

        var body = JsonSerializer.Serialize(new DeviceCommandMessage(id), MessageSerializer.Options);

        Assert.Equal("""{"deviceId":"0f8fad5b-d9cb-469f-a165-70867728950e"}""", body);
    }

    [Fact]
    [Trait("Requirement", "SDS-OPC-273")]
    public void Old_message_names_are_no_longer_commands()
    {
        Assert.False(ManagementMessageConsumer.TryMapCommand("device-config", out _));
        Assert.False(ManagementMessageConsumer.TryMapCommand("stop", out _));
    }
}
