using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class PublishingOptionsTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-15.13")]
    [Trait("Requirement", "SDS-OPC-331")]
    [Trait("Requirement", "SDS-OPC-332")]
    public void No_options_property_reaches_the_value_queue_capacity()
    {
        var properties = typeof(PublishingOptions).GetProperties().Select(p => p.Name);

        Assert.Equal([nameof(PublishingOptions.MaxBatchSize)], properties);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.4")]
    [Trait("Requirement", "FDS-OPC-22.8")]
    [Trait("Requirement", "SDS-OPC-101")]
    public void Max_batch_size_defaults_to_500_messages()
    {
        Assert.Equal(500, new PublishingOptions().MaxBatchSize);
    }
}
