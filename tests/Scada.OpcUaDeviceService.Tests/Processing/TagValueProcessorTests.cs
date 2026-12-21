using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class TagValueProcessorTests
{
    private static readonly DateTime SourceTimestamp = new(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PublishTime = new(2026, 12, 17, 8, 0, 1, DateTimeKind.Utc);

    private static Tag ScaledTag()
    {
        var tag = PipelineFactory.NewTag(DataType.Double);
        (tag.RawMin, tag.RawMax, tag.ScaledMin, tag.ScaledMax) = (0, 10, 0, 1000);
        return tag;
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.1")]
    [Trait("Requirement", "FDS-OPC-12.4")]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "SDS-OPC-79")]
    [Trait("Requirement", "SDS-OPC-362")]
    public void Good_value_is_converted_scaled_and_stamped_with_its_source_timestamp()
    {
        var evaluation = TagValueProcessor.Evaluate(ScaledTag(), PipelineFactory.Good(new Variant(5.0f), SourceTimestamp), PublishTime);

        Assert.Equal(new TagValueProcessor.Evaluation(5.0, 500.0, Quality.Good, SourceTimestamp, false), evaluation);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.5")]
    [Trait("Requirement", "SDS-OPC-79")]
    [Trait("Requirement", "SDS-OPC-98")]
    [Trait("Requirement", "SDS-OPC-362")]
    public void Value_without_source_timestamp_takes_the_publish_time_in_utc()
    {
        var publishTime = new DateTime(2026, 12, 17, 8, 0, 1, DateTimeKind.Unspecified);

        var evaluation = TagValueProcessor.Evaluate(PipelineFactory.NewTag(), new DataValue(new Variant(1.0), StatusCodes.Good), publishTime);

        Assert.Equal(DateTimeKind.Utc, evaluation.Timestamp.Kind);
        Assert.Equal(publishTime.Ticks, evaluation.Timestamp.Ticks);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.24")]
    [Trait("Requirement", "SDS-OPC-90")]
    [Trait("Requirement", "SDS-OPC-347")]
    [Trait("Requirement", "SDS-OPC-362")]
    public void Unconvertible_structure_is_bad_with_no_value_and_flagged()
    {
        var evaluation = TagValueProcessor.Evaluate(PipelineFactory.NewTag(DataType.Json), PipelineFactory.Good(new Variant(new ExtensionObject()), SourceTimestamp), PublishTime);

        Assert.Equal(new TagValueProcessor.Evaluation(null, null, Quality.Bad, SourceTimestamp, true), evaluation);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-90")]
    [Trait("Requirement", "SDS-OPC-362")]
    public void Unconvertible_scalar_is_bad_with_no_value_and_not_flagged_as_structure()
    {
        var evaluation = TagValueProcessor.Evaluate(PipelineFactory.NewTag(DataType.Double), PipelineFactory.Good(new Variant("not a number"), SourceTimestamp), PublishTime);

        Assert.Equal(new TagValueProcessor.Evaluation(null, null, Quality.Bad, SourceTimestamp, false), evaluation);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.23")]
    [Trait("Requirement", "SDS-OPC-326")]
    [Trait("Requirement", "SDS-OPC-362")]
    public void Json_value_of_a_tag_with_ranges_is_bad_with_no_value()
    {
        var tag = ScaledTag();
        tag.DataType = DataType.Json;

        var evaluation = TagValueProcessor.Evaluate(tag, PipelineFactory.Good(new Variant(new ArrayOf<double>(new[] { 1.0, 2.0 })), SourceTimestamp), PublishTime);

        Assert.Equal(new TagValueProcessor.Evaluation(null, null, Quality.Bad, SourceTimestamp, false), evaluation);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.10")]
    [Trait("Requirement", "SDS-OPC-255")]
    [Trait("Requirement", "SDS-OPC-362")]
    public void Non_finite_scaled_value_is_bad_with_no_value()
    {
        var tag = ScaledTag();
        (tag.ScaledMin, tag.ScaledMax) = (-double.MaxValue, double.MaxValue);

        var evaluation = TagValueProcessor.Evaluate(tag, PipelineFactory.Good(new Variant(10.0), SourceTimestamp), PublishTime);

        Assert.Equal(new TagValueProcessor.Evaluation(null, null, Quality.Bad, SourceTimestamp, false), evaluation);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.3")]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-364")]
    [Trait("Requirement", "SDS-OPC-366")]
    public void TryScale_scales_numbers_and_passes_other_values_unchanged()
    {
        Assert.True(TagValueProcessor.TryScale(ScaledTag(), 5, out var scaled));
        Assert.Equal(500.0, scaled);
        Assert.True(TagValueProcessor.TryScale(ScaledTag(), "text", out var unchanged));
        Assert.Equal("text", unchanged);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.3")]
    [Trait("Requirement", "SDS-OPC-98")]
    [Trait("Requirement", "SDS-OPC-364")]
    public void ToUtc_states_every_timestamp_kind_in_utc()
    {
        var local = new DateTime(2026, 12, 17, 9, 0, 0, DateTimeKind.Local);

        Assert.Equal(local.ToUniversalTime(), TagValueProcessor.ToUtc(local));
        Assert.Equal(DateTimeKind.Utc, TagValueProcessor.ToUtc(DateTime.SpecifyKind(SourceTimestamp, DateTimeKind.Unspecified)).Kind);
        Assert.Equal(SourceTimestamp, TagValueProcessor.ToUtc(SourceTimestamp));
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-04.7")]
    [Trait("Requirement", "SDS-EMAP-38")]
    public void Duration_value_is_scaled_with_the_configured_range()
    {
        var kind = new ValueKind(ValueKindType.Duration, new Dictionary<long, string>());

        var evaluation = TagValueProcessor.Evaluate(ScaledTag(), PipelineFactory.Good(new Variant(2.5), SourceTimestamp), PublishTime, kind);

        Assert.Equal(new TagValueProcessor.Evaluation(2.5, 250.0, Quality.Good, SourceTimestamp, false), evaluation);
    }
}
