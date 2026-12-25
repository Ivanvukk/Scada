namespace Scada.TagService.Values;

/// <summary>
/// Source-generated log entries of <see cref="TagValueConsumer"/>.
/// </summary>
internal static partial class TagValueLog
{
    // SDS-TWT-09 — Warning for an unreadable tag value message
    [LoggerMessage(Level = LogLevel.Warning, Message = "Tag value message {DeliveryTag} cannot be read and is dropped")]
    public static partial void Unreadable(ILogger logger, ulong deliveryTag, Exception? exception);

    // SDS-TWT-48 — Error for a failed consume attempt, retried
    [LoggerMessage(Level = LogLevel.Error, Message = "Consuming tag value messages failed, retrying in {Delay} ms")]
    public static partial void ConsumeFailed(ILogger logger, double delay, Exception exception);
}
