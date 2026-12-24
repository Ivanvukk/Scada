namespace Scada.OpcUaDeviceService.Diagnostics;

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

    /// <summary>
    /// Logs a connection event: an attempt start, an attempt outcome, or an SDK connection-state change.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="endpointUrl">Endpoint URL of the server.</param>
    /// <param name="outcome">What happened, such as AttemptStarted, Connected, Failed, or an SDK state.</param>
    // SDS-OPC-139 — Structured entry for every connection event
    [LoggerMessage(EventId = 8, Level = LogLevel.Information,
        Message = "Device {DeviceName} connection to {EndpointUrl}: {Outcome}")]
    public static partial void ConnectionEvent(ILogger logger, string deviceName, string endpointUrl, string outcome);

    /// <summary>
    /// Logs that the publishing interval is above 500 ms.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="publishingInterval">Configured publishing interval in milliseconds.</param>
    // SDS-OPC-160 — Warning for a publishing interval above 500 ms
    [LoggerMessage(EventId = 9, Level = LogLevel.Warning,
        Message = "Device {DeviceName} has publishing interval {PublishingInterval} ms, above 500 ms")]
    public static partial void PublishingIntervalAboveLimit(ILogger logger, string deviceName, int publishingInterval);

    /// <summary>
    /// Logs that the scan rate of a tag is above 500 ms.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="tagName">Name of the tag.</param>
    /// <param name="scanRate">Configured scan rate in milliseconds.</param>
    // SDS-OPC-186 — Warning for a scan rate above 500 ms
    [LoggerMessage(EventId = 10, Level = LogLevel.Warning,
        Message = "Tag {TagName} has scan rate {ScanRate} ms, above 500 ms")]
    public static partial void ScanRateAboveLimit(ILogger logger, string tagName, int scanRate);

    /// <summary>
    /// Logs a tag address that is not a valid NodeId.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="exception">Parse failure.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="tagName">Name of the tag.</param>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="address">Configured tag address.</param>
    // SDS-OPC-75 — Error for an invalid tag address
    [LoggerMessage(EventId = 11, Level = LogLevel.Error,
        Message = "Device {DeviceName} tag {TagName} ({TagId}) has address {Address}, which is not a valid NodeId")]
    public static partial void TagAddressInvalid(ILogger logger, Exception exception, string deviceName, string tagName, Guid tagId, string address);

    /// <summary>
    /// Logs a monitored item that the server or the client refused.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="tagName">Name of the tag.</param>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="statusCode">Status code of the refusal.</param>
    // SDS-OPC-277 — Error for a rejected monitored item
    [LoggerMessage(EventId = 12, Level = LogLevel.Error,
        Message = "Device {DeviceName} tag {TagName} ({TagId}) could not be monitored: {StatusCode}")]
    public static partial void MonitoredItemRejected(ILogger logger, string deviceName, string tagName, Guid tagId, Opc.Ua.StatusCode statusCode);

    /// <summary>
    /// Logs a tag that is invalid and therefore not monitored.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="tagName">Name of the tag.</param>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="reason">Why the tag is invalid.</param>
    // SDS-OPC-15, SDS-OPC-169, SDS-OPC-170 — Error for an invalid tag
    [LoggerMessage(EventId = 13, Level = LogLevel.Error,
        Message = "Device {DeviceName} tag {TagName} ({TagId}) is invalid and not monitored: {Reason}")]
    public static partial void TagInvalid(ILogger logger, string deviceName, string tagName, Guid tagId, string reason);

    /// <summary>
    /// Logs a keep-alive interval revised by the server above the requested one.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="keepAliveInterval">Revised keep-alive interval in milliseconds.</param>
    // SDS-OPC-286 — Warning with the revised keep-alive interval
    [LoggerMessage(EventId = 14, Level = LogLevel.Warning,
        Message = "Device {DeviceName} server revised the keep-alive interval to {KeepAliveInterval} ms, above the requested interval")]
    public static partial void KeepAliveIntervalRevised(ILogger logger, string deviceName, double keepAliveInterval);

    // SDS-OPC-64, SDS-OPC-314, SDS-OPC-315 — Error for a failed connection attempt
    [LoggerMessage(EventId = 15, Level = LogLevel.Error,
        Message = "Connection attempt of device {DeviceName} failed with status {StatusCode}: {ErrorMessage}")]
    public static partial void ConnectAttemptFailed(ILogger logger, Exception exception, string deviceName, Opc.Ua.StatusCode? statusCode, string? errorMessage);

    /// <summary>
    /// Logs a server-defined structure data type whose definition could not be loaded.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="dataTypeName">Browse name of the structure data type.</param>
    // SDS-OPC-329 — Error naming the device and the data type
    [LoggerMessage(EventId = 16, Level = LogLevel.Error,
        Message = "Device {DeviceName} could not load the definition of structure data type {DataTypeName}")]
    public static partial void StructureTypeLoadFailed(ILogger logger, string deviceName, string dataTypeName);

    /// <summary>
    /// Logs a server write result that arrived after the write cutoff had replied outcome unknown.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="tagName">Name of the tag.</param>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="statusCode">Status code the server returned.</param>
    // SDS-OPC-224 — Warning for a late write result
    [LoggerMessage(EventId = 17, Level = LogLevel.Warning,
        Message = "Write to tag {TagName} ({TagId}) returned {StatusCode} after the reply deadline, outcome unknown was replied")]
    public static partial void LateWriteResult(ILogger logger, string tagName, Guid tagId, Opc.Ua.StatusCode statusCode);

    /// <summary>
    /// Logs a structure value of a tag that cannot be converted to JSON.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="tagName">Name of the tag.</param>
    /// <param name="tagId">Id of the tag.</param>
    // SDS-OPC-348 — Warning naming the device and the tag
    [LoggerMessage(EventId = 18, Level = LogLevel.Warning,
        Message = "Device {DeviceName} tag {TagName} ({TagId}) has a structure value that cannot be converted to JSON")]
    public static partial void StructureNotConvertible(ILogger logger, string deviceName, string tagName, Guid tagId);

    /// <summary>
    /// Logs that the device connects with the Basic256 security policy.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-EMAP-12 — Basic256 warning at attempt start
    [LoggerMessage(EventId = 19, Level = LogLevel.Warning,
        Message = "Device {DeviceName} has security policy Basic256 set")]
    public static partial void Basic256Set(ILogger logger, string deviceName);

    /// <summary>
    /// Logs a tag address whose namespace URI is not in the namespace table of the server.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="tagName">Name of the tag.</param>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="address">Configured tag address.</param>
    // SDS-CMP-18 — Error for a missing namespace URI
    [LoggerMessage(EventId = 20, Level = LogLevel.Error,
        Message = "Tag {TagName} ({TagId}) has address {Address}, whose namespace URI is not in the namespace table of the server")]
    public static partial void NamespaceUriMissing(ILogger logger, string tagName, Guid tagId, string address);

    /// <summary>
    /// Logs a browse path address that does not lead to exactly one node.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="tagName">Name of the tag.</param>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="address">Configured tag address.</param>
    // SDS-CMP-27 — Error for an unresolved browse path
    [LoggerMessage(EventId = 21, Level = LogLevel.Error,
        Message = "Tag {TagName} ({TagId}) has browse path address {Address}, which does not lead to exactly one node")]
    public static partial void BrowsePathNotResolved(ILogger logger, string tagName, Guid tagId, string address);

    /// <summary>
    /// Logs a model change or NodeVersion item that cannot be monitored.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-CMP-40 — Error for an unmonitored model change or NodeVersion
    [LoggerMessage(EventId = 22, Level = LogLevel.Error,
        Message = "Device {DeviceName} cannot monitor the model changes or the NodeVersion of a container")]
    public static partial void ModelWatchRejected(ILogger logger, string deviceName);

    /// <summary>
    /// Logs a discovery that ended because its session ended.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-CMP-116 — Information for a discovery ended with its session
    [LoggerMessage(EventId = 23, Level = LogLevel.Information,
        Message = "Discovery of the interfaces of device {DeviceName} ended with its session")]
    public static partial void DiscoveryEnded(ILogger logger, string deviceName);

    /// <summary>
    /// Logs an event item of an Interface that the server did not create.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="interfaceName">BrowseName of the Interface.</param>
    /// <param name="statusCode">Status code of the server.</param>
    // SDS-CMP-127 — Error for an event item not created
    [LoggerMessage(EventId = 24, Level = LogLevel.Error,
        Message = "Device {DeviceName} cannot monitor the events of interface {InterfaceName}, status {StatusCode}")]
    public static partial void EventItemRejected(ILogger logger, string deviceName, string interfaceName, Opc.Ua.StatusCode statusCode);

    /// <summary>
    /// Logs a received event that could not be handled and is dropped.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="exception">Failure that stopped the handling.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="interfaceName">BrowseName of the Interface.</param>
    // SDS-CMP-129 — Error for a dropped event
    [LoggerMessage(EventId = 25, Level = LogLevel.Error,
        Message = "Device {DeviceName} dropped an event of interface {InterfaceName} that could not be handled")]
    public static partial void EventDropped(ILogger logger, Exception exception, string deviceName, string interfaceName);

    /// <summary>
    /// Logs a condition refresh that the server does not support, after which the session continues without it.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="statusCode">Status code of the server.</param>
    // SDS-CMP-132 — Warning for an unsupported condition refresh
    [LoggerMessage(EventId = 26, Level = LogLevel.Warning,
        Message = "Device {DeviceName} does not support the condition refresh, status {StatusCode}")]
    public static partial void ConditionRefreshNotSupported(ILogger logger, string deviceName, Opc.Ua.StatusCode statusCode);

    /// <summary>
    /// Logs a failed discovery of the companion interfaces.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="exception">Failure that ended the discovery.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-CMP-42 — Error for a failed discovery
    [LoggerMessage(EventId = 27, Level = LogLevel.Error,
        Message = "Discovery of the companion interfaces failed for device {DeviceName}")]
    public static partial void DiscoveryFailed(ILogger logger, Exception exception, string deviceName);

    /// <summary>
    /// Logs a server method call result that arrived after the call cutoff had replied outcome unknown.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="interfaceName">Interface named in the request.</param>
    /// <param name="objectPath">Object path named in the request.</param>
    /// <param name="methodName">Method named in the request.</param>
    /// <param name="statusCode">Status code the server returned.</param>
    // SDS-CMP-143 — Warning for a late method call result
    [LoggerMessage(EventId = 28, Level = LogLevel.Warning,
        Message = "Call of method {MethodName} of object {ObjectPath} of {InterfaceName} on device {DeviceName} returned {StatusCode} after the reply deadline, outcome unknown was replied")]
    public static partial void LateCallResult(ILogger logger, string deviceName, string interfaceName, string objectPath, string methodName, Opc.Ua.StatusCode statusCode);

    /// <summary>
    /// Logs a listed variable left out of discovery because its DataType or ValueRank read was Bad.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="browsePath">Browse path of the variable below its component.</param>
    // SDS-CMP-170 — Warning for an unreadable variable data type
    [LoggerMessage(EventId = 31, Level = LogLevel.Warning,
        Message = "Variable {BrowsePath} of device {DeviceName} left out of discovery because its data type could not be read")]
    public static partial void VariableDataTypeUnreadable(ILogger logger, string deviceName, string browsePath);

    /// <summary>
    /// Logs the start of an overflow episode of the event queue.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-CMP-186 — Warning at event queue overflow episode start
    [LoggerMessage(EventId = 32, Level = LogLevel.Warning,
        Message = "Event queue of device {DeviceName} is full, the oldest event records are being discarded")]
    public static partial void EventQueueOverflowStarted(ILogger logger, string deviceName);

    /// <summary>
    /// Logs the end of an overflow episode of the event queue with the number of discarded event records.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="droppedCount">Number of event records discarded during the episode.</param>
    // SDS-CMP-187 — Warning with the discarded count at episode end
    [LoggerMessage(EventId = 33, Level = LogLevel.Warning,
        Message = "Event queue overflow of device {DeviceName} ended, {DroppedCount} event records were discarded")]
    public static partial void EventQueueOverflowEnded(ILogger logger, string deviceName, long droppedCount);

    /// <summary>
    /// Logs a failed write of a batch of event records into the event store, before the retry delay.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="exception">Failure of the write.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-CMP-192 — Warning per failed event store write
    [LoggerMessage(EventId = 34, Level = LogLevel.Warning,
        Message = "Writing event records of device {DeviceName} into the event store failed, retrying")]
    public static partial void EventStoreWriteFailed(ILogger logger, Exception exception, string deviceName);

    /// <summary>
    /// Logs the start of an overflow episode of the alarm queue.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-CMP-206 — Warning at alarm queue overflow episode start
    [LoggerMessage(EventId = 35, Level = LogLevel.Warning,
        Message = "Alarm queue of device {DeviceName} is full, the oldest alarm change records are being discarded")]
    public static partial void AlarmQueueOverflowStarted(ILogger logger, string deviceName);

    /// <summary>
    /// Logs the end of an overflow episode of the alarm queue with the number of discarded alarm change records.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="droppedCount">Number of alarm change records discarded during the episode.</param>
    // SDS-CMP-206 — Warning with the discarded count at episode end
    [LoggerMessage(EventId = 36, Level = LogLevel.Warning,
        Message = "Alarm queue overflow of device {DeviceName} ended, {DroppedCount} alarm change records were discarded")]
    public static partial void AlarmQueueOverflowEnded(ILogger logger, string deviceName, long droppedCount);

    /// <summary>
    /// Logs a failed write of a batch of alarm change records into the alarm store, before the retry delay.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="exception">Failure of the write.</param>
    /// <param name="deviceName">Name of the served device.</param>
    // SDS-CMP-207 — Warning per failed alarm store write
    [LoggerMessage(EventId = 37, Level = LogLevel.Warning,
        Message = "Writing alarm change records of device {DeviceName} into the alarm store failed, retrying")]
    public static partial void AlarmStoreWriteFailed(ILogger logger, Exception exception, string deviceName);

    /// <summary>
    /// Logs a method call or the event types of a facet left out because the server does not list the facet.
    /// </summary>
    /// <param name="logger">Logger to write to.</param>
    /// <param name="deviceName">Name of the served device.</param>
    /// <param name="facet">Profile URI of the missing facet.</param>
    // SDS-CMP-102 — Call or event types left out for a missing facet
    [LoggerMessage(EventId = 38, Level = LogLevel.Warning,
        Message = "Device {DeviceName} does not list facet {Facet}, its method call or event types are left out")]
    public static partial void FacetMissing(ILogger logger, string deviceName, string facet);
}
