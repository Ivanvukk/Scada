namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes tag value changes to other services.
/// </summary>
public interface ITagValuePublisher
{
    /// <summary>
    /// Raised when the message broker has become available, after the first connection and after every recovery.
    /// </summary>
    // SDS-OPC-103, SDS-OPC-196 — Broker available signal for the full republish
    event Action? BrokerAvailable;

    /// <summary>
    /// Raised when the connection to the message broker has been shut down.
    /// </summary>
    // SDS-OPC-236 — Broker unavailable signal for the pipeline
    event Action? BrokerUnavailable;

    /// <summary>
    /// Name of the served device, for the <c>{DeviceName}</c> of Error entries.
    /// </summary>
    // SDS-OPC-141, SDS-OPC-278 — Device name for publisher Error entries
    string DeviceName { get; set; }

    /// <summary>
    /// Publishes every message of the batch, then awaits their confirmations together.
    /// A failure of one message does not stop the others.
    /// </summary>
    /// <param name="messages">Messages to publish. The list is not used after the returned task completes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of messages confirmed by the broker.</returns>
    // SDS-OPC-101, SDS-OPC-198, SDS-OPC-250 — Batch publish returning the confirmed count
    ValueTask<int> PublishBatchAsync(IReadOnlyList<TagValueChanged> messages, CancellationToken cancellationToken);

    /// <summary>
    /// Publishes a batch of Bad messages on a path that value batches never use or lock.
    /// </summary>
    /// <param name="messages">Messages to publish. The list is not used after the returned task completes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of messages confirmed by the broker.</returns>
    // SDS-OPC-181 — Priority publish path for Bad batches
    ValueTask<int> PublishPriorityBatchAsync(IReadOnlyList<TagValueChanged> messages, CancellationToken cancellationToken);
}
