namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Settings of the value reader, bound from section <c>Publishing</c>.
/// </summary>
public sealed class PublishingOptions
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "Publishing";

    /// <summary>
    /// Maximum number of messages the value reader publishes before awaiting their confirmations.
    /// </summary>
    // SDS-OPC-101 — Batch size, default 500
    public int MaxBatchSize { get; set; } = 500;
}
