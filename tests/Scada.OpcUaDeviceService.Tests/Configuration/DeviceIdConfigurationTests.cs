using Microsoft.Extensions.Configuration;
using Scada.OpcUaDeviceService.Configuration;

namespace Scada.OpcUaDeviceService.Tests.Configuration;

public sealed class DeviceIdConfigurationTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "SDS-OPC-351")]
    [Trait("Requirement", "SDS-OPC-03")]
    public void Device_id_is_read_from_Device_Id()
    {
        var id = Guid.NewGuid();
        var configuration = Build(id.ToString());

        Assert.True(DeviceIdConfiguration.TryRead(configuration, out var deviceId));
        Assert.Equal(id, deviceId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "SDS-OPC-351")]
    public void Missing_or_invalid_device_id_is_not_read(string? value)
    {
        Assert.False(DeviceIdConfiguration.TryRead(Build(value), out var deviceId));
        Assert.Equal(Guid.Empty, deviceId);
    }

    private static IConfiguration Build(string? value) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [DeviceIdConfiguration.Key] = value })
        .Build();
}
