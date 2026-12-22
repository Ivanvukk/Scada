namespace Scada.ManagementService.Messaging;

/// <summary>
/// Source-generated log entries of the Machine description broker classes.
/// </summary>
internal static partial class MachineDescriptionLog
{
    // SDS-MD-08 — Error for an unreadable discovery result message
    [LoggerMessage(Level = LogLevel.Error, Message = "Discovery result message {DeliveryTag} cannot be read, nothing is stored")]
    public static partial void Unreadable(ILogger logger, ulong deliveryTag, Exception exception);

    // SDS-MD-11 — Warning for a device without Device configuration
    [LoggerMessage(Level = LogLevel.Warning, Message = "Discovery result message names device {DeviceId}, which has no device configuration, nothing is stored")]
    public static partial void UnknownDevice(ILogger logger, Guid deviceId);

    // SDS-MD-32 — Error for a Machine description that was not saved
    [LoggerMessage(Level = LogLevel.Error, Message = "Storing the machine description of device {DeviceId} failed")]
    public static partial void SaveFailed(ILogger logger, Guid deviceId, Exception exception);

    // SDS-MD-34 — Error for a failed consumer start, retried
    [LoggerMessage(Level = LogLevel.Error, Message = "Consuming discovery result messages failed, retrying in {Delay} ms")]
    public static partial void ConsumeFailed(ILogger logger, double delay, Exception exception);
}
