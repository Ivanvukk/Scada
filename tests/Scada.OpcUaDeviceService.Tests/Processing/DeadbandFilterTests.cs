using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class DeadbandFilterTests
{
    private readonly DeadbandFilter _filter = new();

    private static Tag NewTag(double deadband = 0.0) => new() { Id = Guid.NewGuid(), Deadband = deadband };

    private bool Send(Tag tag, object? value, Quality quality = Quality.Good)
        => _filter.ShouldSend(tag, value, quality);

    [Theory]
    [Trait("Requirement", "FDS-OPC-13.1")]
    [Trait("Requirement", "SDS-OPC-82")]
    [InlineData(10.0, 10.4)]
    [InlineData(10.0, 9.6)]
    [InlineData(10.0, 10.0 + 0.4999)]
    public void Numeric_change_below_deadband_with_unchanged_quality_is_not_published(double first, double second)
    {
        var tag = NewTag(deadband: 0.5);
        Assert.True(Send(tag, first));

        Assert.False(Send(tag, second));
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-13.2")]
    [Trait("Requirement", "SDS-OPC-82")]
    [InlineData(10.0, 10.5)]
    [InlineData(10.0, 9.5)]
    [InlineData(10.0, 12.0)]
    public void Numeric_change_of_at_least_the_deadband_is_published(double first, double second)
    {
        var tag = NewTag(deadband: 0.5);
        Assert.True(Send(tag, first));

        Assert.True(Send(tag, second));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.1")]
    [Trait("Requirement", "FDS-OPC-13.2")]
    [Trait("Requirement", "SDS-OPC-82")]
    [Trait("Requirement", "SDS-OPC-86")]
    public void Deadband_is_measured_from_the_last_published_value_not_the_last_received()
    {
        var tag = NewTag(deadband: 1.0);
        Assert.True(Send(tag, 10.0));
        Assert.False(Send(tag, 10.6));

        // 11.2 is 0.6 from the suppressed 10.6 but 1.2 from the published 10.0.
        Assert.True(Send(tag, 11.2));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.2")]
    [Trait("Requirement", "SDS-OPC-82")]
    public void Integer_values_are_compared_numerically_against_the_deadband()
    {
        var tag = NewTag(deadband: 5);
        Assert.True(Send(tag, 100));
        Assert.False(Send(tag, 104));

        Assert.True(Send(tag, 105));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.2")]
    [Trait("Requirement", "SDS-OPC-82")]
    public void Any_numeric_change_is_published_when_deadband_is_zero()
    {
        var tag = NewTag(deadband: 0.0);
        Assert.True(Send(tag, 1.0));

        Assert.True(Send(tag, 1.0000001));
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-13.3")]
    [Trait("Requirement", "SDS-OPC-83")]
    [InlineData(0.0, 42.0, Quality.Good)]
    [InlineData(0.0, 42.0, Quality.Bad)]
    [InlineData(0.0, "running", Quality.Good)]
    [InlineData(0.0, true, Quality.Uncertain)]
    [InlineData(1.0, null, Quality.Bad)]
    public void Equal_value_and_quality_is_not_published(double deadband, object? value, Quality quality)
    {
        var tag = NewTag(deadband);
        Assert.True(Send(tag, value, quality));

        Assert.False(Send(tag, value, quality));
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-13.4")]
    [Trait("Requirement", "SDS-OPC-84")]
    [InlineData(Quality.Good, Quality.Bad)]
    [InlineData(Quality.Bad, Quality.Good)]
    [InlineData(Quality.Good, Quality.Uncertain)]
    public void Quality_change_is_published_regardless_of_deadband(Quality first, Quality second)
    {
        var tag = NewTag(deadband: 100.0);
        Assert.True(Send(tag, 10.0, first));

        Assert.True(Send(tag, 10.0, second));
        Assert.True(Send(tag, 10.5, first));
    }

    [Theory]
    [Trait("Requirement", "FDS-OPC-13.5")]
    [Trait("Requirement", "SDS-OPC-85")]
    [InlineData("open", "closed")]
    [InlineData(true, false)]
    [InlineData("1.0", "1.1")]
    public void Differing_non_numeric_value_is_published_regardless_of_deadband(object first, object second)
    {
        var tag = NewTag(deadband: 100.0);
        Assert.True(Send(tag, first));

        Assert.True(Send(tag, second));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.5")]
    [Trait("Requirement", "SDS-OPC-85")]
    public void Change_between_numeric_and_non_numeric_value_is_published()
    {
        var tag = NewTag(deadband: 100.0);
        Assert.True(Send(tag, 1.0));

        Assert.True(Send(tag, "1"));
        Assert.True(Send(tag, null));
        Assert.True(Send(tag, 1.0));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.3")]
    [Trait("Requirement", "SDS-OPC-86")]
    public void Passed_value_is_recorded_as_last_published_immediately()
    {
        var tag = NewTag(deadband: 0.0);

        Assert.True(Send(tag, 7.0));

        // No broker confirmation happens in between: the record is made by ShouldSend itself.
        Assert.False(Send(tag, 7.0));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.1")]
    [Trait("Requirement", "SDS-OPC-86")]
    public void Suppressed_value_is_not_recorded()
    {
        var tag = NewTag(deadband: 1.0);
        Assert.True(Send(tag, 0.0));
        Assert.False(Send(tag, 0.9));

        Assert.False(Send(tag, 0.0));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.1")]
    [Trait("Requirement", "SDS-OPC-82")]
    public void Tags_are_filtered_independently()
    {
        var a = NewTag(deadband: 1.0);
        var b = NewTag(deadband: 1.0);
        Assert.True(Send(a, 10.0));

        Assert.True(Send(b, 10.5));
        Assert.False(Send(a, 10.5));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.4")]
    [Trait("Requirement", "SDS-OPC-69")]
    public void First_value_after_reset_is_published_regardless_of_deadband()
    {
        var tag = NewTag(deadband: 100.0);
        Assert.True(Send(tag, 10.0));

        _filter.Reset();

        Assert.True(Send(tag, 10.0));
        Assert.False(Send(tag, 10.0));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.3")]
    [Trait("Requirement", "FDS-OPC-13.5")]
    [Trait("Requirement", "SDS-OPC-83")]
    [Trait("Requirement", "SDS-OPC-327")]
    public void Json_value_is_compared_as_a_whole_and_never_against_the_deadband()
    {
        var filter = new DeadbandFilter();
        var tag = new Tag { Id = Guid.NewGuid(), Deadband = 1000 };

        Assert.True(filter.ShouldSend(tag, System.Text.Json.Nodes.JsonNode.Parse("{\"a\":[1,2]}"), Quality.Good));
        Assert.False(filter.ShouldSend(tag, System.Text.Json.Nodes.JsonNode.Parse("{\"a\":[1,2]}"), Quality.Good));
        Assert.True(filter.ShouldSend(tag, System.Text.Json.Nodes.JsonNode.Parse("{\"a\":[1,3]}"), Quality.Good));
        Assert.True(filter.ShouldSend(tag, 5.0, Quality.Good));
    }
}
