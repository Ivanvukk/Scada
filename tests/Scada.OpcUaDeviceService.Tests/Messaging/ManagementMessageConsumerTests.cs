using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class ManagementMessageConsumerTests
{
    [Theory]
    [InlineData("device-config", DeviceCommand.DeviceConfig)]
    [InlineData("tag-config", DeviceCommand.TagConfig)]
    [InlineData("start", DeviceCommand.Start)]
    [InlineData("stop", DeviceCommand.Stop)]
    [Trait("Requirement", "FDS-OPC-05.1")]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-05.4")]
    [Trait("Requirement", "FDS-OPC-05.8")]
    [Trait("Requirement", "SDS-OPC-29")]
    [Trait("Requirement", "SDS-OPC-30")]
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

        Assert.Equal("scada.device.0f8fad5b-d9cb-469f-a165-70867728950e", MessageContracts.DeviceQueue(id));
    }
}
