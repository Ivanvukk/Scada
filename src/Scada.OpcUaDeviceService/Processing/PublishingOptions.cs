namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Settings of the value channel and the value reader, bound from section <c>Publishing</c>.
/// </summary>
public sealed class PublishingOptions
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "Publishing";

    /// <summary>
    /// Capacity of the value channel in queued values.
    /// </summary>
    // SDS-OPC-100 — Value channel capacity, default 100,000
    public int QueueCapacity { get; set; } = 100_000;

    /// <summary>
    /// Maximum number of messages the value reader publishes before awaiting their confirmations.
    /// </summary>
    // SDS-OPC-101 — Batch size, default 500
    public int MaxBatchSize { get; set; } = 500;
}
