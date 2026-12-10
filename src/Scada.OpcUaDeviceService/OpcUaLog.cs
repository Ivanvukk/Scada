namespace Scada.OpcUaDeviceService;

/// <summary>
/// Source-generated log methods of the service.
/// </summary>
internal static partial class OpcUaLog
{
    /// <summary>
    /// Logs the start of an overflow episode of the value channel.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-OPC-228 — Warning at overflow episode start
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning,
        Message = "Value queue of device {DeviceName} is full, the oldest values are being discarded")]
    public static partial void ValueQueueOverflowStarted(ILogger logger, string deviceName);

    /// <summary>
    /// Logs the end of an overflow episode of the value channel with the number of discarded values.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="droppedCount">Number of values discarded during the episode.</param>
    // SDS-OPC-231 — Warning with the discarded count at episode end
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning,
        Message = "Value queue overflow of device {DeviceName} ended, {DroppedCount} values were discarded")]
    public static partial void ValueQueueOverflowEnded(ILogger logger, string deviceName, long droppedCount);

    /// <summary>
    /// Logs a start command that is ignored because the device is disabled.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-OPC-201 — Warning for a start command on a disabled device
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning,
        Message = "Start command for device {DeviceName} ignored because the device is disabled")]
    public static partial void StartIgnoredDisabled(ILogger logger, string deviceName);

    /// <summary>
    /// Logs that the application certificate expires soon.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="notAfter">End of the validity period in UTC.</param>
    // SDS-OPC-53 — Warning with the expiry date
    [LoggerMessage(EventId = 4, Level = LogLevel.Warning,
        Message = "Application certificate expires at {NotAfter:O}")]
    public static partial void ApplicationCertificateExpiring(ILogger logger, DateTime notAfter);

    /// <summary>
    /// Logs that untrusted server certificates are accepted automatically.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-OPC-174 — Auto-accept warning at attempt start
    [LoggerMessage(EventId = 5, Level = LogLevel.Warning,
        Message = "Device {DeviceName} has auto-accept of untrusted server certificates on")]
    public static partial void AutoAcceptOn(ILogger logger, string deviceName);

    /// <summary>
    /// Logs that the device connects with security mode None.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-OPC-175 — Security mode None warning at attempt start
    [LoggerMessage(EventId = 6, Level = LogLevel.Warning,
        Message = "Device {DeviceName} has security mode None set")]
    public static partial void SecurityModeNone(ILogger logger, string deviceName);

    /// <summary>
    /// Logs that a user name and password are used without message security.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-OPC-176, SDS-OPC-177 — Unencrypted credentials warning at attempt start
    [LoggerMessage(EventId = 7, Level = LogLevel.Warning,
        Message = "Device {DeviceName} uses UserName authentication with security mode None, the user name and password may cross the network unencrypted")]
    public static partial void UserNameWithoutSecurity(ILogger logger, string deviceName);
}
