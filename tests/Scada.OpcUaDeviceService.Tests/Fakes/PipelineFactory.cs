using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Builds a <see cref="TagValuePipeline"/> with fakes at its boundaries.
/// </summary>
internal sealed class PipelineFactory
{
    public FakeTagValuePublisher Publisher { get; } = new();
    public DeadbandFilter Filter { get; } = new();
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
    public ListLogger<TagValuePipeline> Logger { get; } = new();
    public FakeMeterFactory MeterFactory { get; } = new();
    public OpcUaDeviceMetrics Metrics => _metrics ??= MeterFactory.CreateMetrics();
    private OpcUaDeviceMetrics? _metrics;

    /// <summary>Creates the pipeline. By default the broker is reported available, which clears the broker-down flag.</summary>
    /// <remarks>Without <paramref name="queueCapacity"/>, the pipeline is built by its public constructor, with the fixed capacity.</remarks>
    public TagValuePipeline Create(int? queueCapacity = null, int maxBatchSize = 500, bool brokerAvailable = true)
    {
        var options = Options.Create(new PublishingOptions { MaxBatchSize = maxBatchSize });
        var pipeline = queueCapacity is { } capacity
            ? new TagValuePipeline(Publisher, Filter, Time, options, Metrics, Logger, capacity)
            : new TagValuePipeline(Publisher, Filter, Time, options, Metrics, Logger);
        if (brokerAvailable)
        {
            Publisher.RaiseBrokerAvailable();
        }

        return pipeline;
    }

    public DateTime Now => Time.GetUtcNow().UtcDateTime;

    public static Tag NewTag(DataType dataType = DataType.Double, double deadband = 0.0)
        => new() { Id = Guid.NewGuid(), Name = "T", DataType = dataType, Deadband = deadband };

    public static DataValue Good(Variant value, DateTime sourceTimestamp)
        => new(value, StatusCodes.Good, new DateTimeUtc(sourceTimestamp));
}
