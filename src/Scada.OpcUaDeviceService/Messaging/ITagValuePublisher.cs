namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Publishes tag value changes to other services.
/// </summary>
public interface ITagValuePublisher
{
    /// <summary>
    /// Publishes a value change.
    /// </summary>
    /// <param name="message">The value change.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    ValueTask PublishAsync(TagValueChanged message, CancellationToken cancellationToken);
}
