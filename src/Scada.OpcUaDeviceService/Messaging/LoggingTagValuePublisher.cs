namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Writes value changes to the log. Temporary until the RabbitMQ publisher is added.
/// </summary>
public sealed class LoggingTagValuePublisher(ILogger<LoggingTagValuePublisher> logger) : ITagValuePublisher
{
    /// <inheritdoc />
    public ValueTask PublishAsync(TagValueChanged message, CancellationToken cancellationToken)
    {
        logger.LogInformation("Value changed: {TagId} = {Value} ({Quality}) at {Timestamp:O}",
            message.TagId, message.Value, message.Quality, message.Timestamp);
        return ValueTask.CompletedTask;
    }
}
