using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class PublishingOptionsTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-15.4")]
    [Trait("Requirement", "SDS-OPC-100")]
    public void Queue_capacity_defaults_to_100000_values()
    {
        Assert.Equal(100_000, new PublishingOptions().QueueCapacity);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.4")]
    [Trait("Requirement", "FDS-OPC-22.3")]
    [Trait("Requirement", "SDS-OPC-101")]
    public void Max_batch_size_defaults_to_500_messages()
    {
        Assert.Equal(500, new PublishingOptions().MaxBatchSize);
    }
}
