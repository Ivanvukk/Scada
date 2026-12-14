using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Opc.Ua;
using Scada.Domain.Tags;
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
    public TagValuePipeline Create(int queueCapacity = 100_000, int maxBatchSize = 500, bool brokerAvailable = true)
    {
        var pipeline = new TagValuePipeline(Publisher, Filter, Time,
            Options.Create(new PublishingOptions { QueueCapacity = queueCapacity, MaxBatchSize = maxBatchSize }), Metrics, Logger);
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
