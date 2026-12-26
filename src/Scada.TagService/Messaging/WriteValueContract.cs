using Scada.Messaging;

namespace Scada.TagService.Messaging;

/// <summary>
/// The TagService's own copy of the write queue and bodies of ADR-0002 sections 3 and 4.
/// </summary>
// SDS-MLD-73 — Own copy of the write wire contract
internal static class WriteValueContract
{
    /// <summary>Suffix of the write queue name after the device queue name.</summary>
    private const string WriteQueueSuffix = ".write";

    /// <summary>Returns the write queue <c>scada.device.{deviceId}.write</c> of a device.</summary>
    /// <param name="deviceId">Id of the device.</param>
    public static string WriteQueue(Guid deviceId) => string.Concat(BrokerContracts.DeviceQueue(deviceId), WriteQueueSuffix);
}

/// <summary>
/// Write request on the write queue of a device.
/// </summary>
/// <param name="TagId">Id of the output tag.</param>
/// <param name="Value">Value to write.</param>
/// <param name="RequestTimestamp">UTC time at which the request was built.</param>
// SDS-MLD-73 — Body tagId, value, requestTimestamp
internal sealed record WriteValueRequest(Guid TagId, bool Value, DateTime RequestTimestamp);

/// <summary>
/// Reply of the device service to one write request.
/// </summary>
/// <param name="Result">Kind of the reply.</param>
/// <param name="StatusCode">Server status code when <paramref name="Result"/> is <see cref="WriteResult.ServerStatus"/>, otherwise <c>null</c>.</param>
/// <param name="Reason">Rejection reason when <paramref name="Result"/> is <see cref="WriteResult.Rejected"/>, otherwise <c>null</c>.</param>
// SDS-MLD-73 — Body result, statusCode, reason
internal sealed record WriteValueResponse(WriteResult Result, uint? StatusCode, WriteRejectReason? Reason);

/// <summary>
/// Kind of a write reply. The numbers are the wire values of <c>result</c>.
/// </summary>
// SDS-MLD-73 — Wire numbers of WriteResult
internal enum WriteResult
{
    /// <summary>The server returned a status code.</summary>
    ServerStatus = 0,

    /// <summary>The device service rejected the request without writing.</summary>
    Rejected = 1,

    /// <summary>The value may or may not have been written.</summary>
    OutcomeUnknown = 2
}

/// <summary>
/// Why a write request was rejected. The numbers are the wire values of <c>reason</c>.
/// </summary>
// SDS-MLD-73 — Wire numbers of WriteRejectReason
internal enum WriteRejectReason
{
    /// <summary>The tag is not in the configuration of the device.</summary>
    UnknownTag = 0,

    /// <summary>The tag is disabled.</summary>
    TagDisabled = 1,

    /// <summary>The tag is an input tag.</summary>
    InputTag = 2,

    /// <summary>The tag is read-only.</summary>
    ReadOnly = 3,

    /// <summary>The device is not Connected.</summary>
    NotConnected = 4,

    /// <summary>The request is older than the device service accepts.</summary>
    RequestTooOld = 5,

    /// <summary>The value cannot be converted.</summary>
    ConversionFailed = 6,

    /// <summary>The value is out of the range of the server data type.</summary>
    OutOfRange = 7,

    /// <summary>The write was not sent in time.</summary>
    Timeout = 8
}
