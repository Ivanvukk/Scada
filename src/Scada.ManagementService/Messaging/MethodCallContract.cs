using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.Messaging;

namespace Scada.ManagementService.Messaging;

/// <summary>
/// The ManagementService's own copy of the method call queue and bodies of ADR-0002 sections 3 and 4 (amendment 16).
/// </summary>
// SDS-JOB-46, SDS-JOB-47 — Own copy of the method call wire contract
internal static class MethodCallContract
{
    /// <summary>Suffix of the call queue name after the device queue name.</summary>
    private const string CallQueueSuffix = ".call";

    /// <summary>Content type of a request body.</summary>
    public const string ContentType = "application/json";

    /// <summary>Serializer options of the bodies: camelCase names, enums as integers.</summary>
    // SDS-JOB-47 — camelCase names, enums as integers
    public static JsonSerializerOptions SerializerOptions { get; } = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Returns the call queue <c>scada.device.{deviceId}.call</c> of a device.</summary>
    /// <param name="deviceId">Id of the device.</param>
    // SDS-JOB-47 — Device queue name followed by .call
    public static string CallQueue(Guid deviceId) => string.Concat(BrokerContracts.DeviceQueue(deviceId), CallQueueSuffix);
}

/// <summary>
/// Method call request on the call queue of a device.
/// </summary>
/// <param name="InterfaceName">BrowseName of the Interface.</param>
/// <param name="ObjectPath">Browse path of the object under the Interface, <c>/</c>-separated.</param>
/// <param name="MethodName">BrowseName of the method.</param>
/// <param name="Inputs">One JSON value per input argument, in order.</param>
/// <param name="RequestTimestamp">UTC time at which the request was built.</param>
// SDS-JOB-46 — Body interfaceName, objectPath, methodName, inputs, requestTimestamp
internal sealed record MethodCallRequest(
    string InterfaceName, string? ObjectPath, string MethodName, IReadOnlyList<JsonNode?> Inputs, DateTime RequestTimestamp);

/// <summary>
/// Reply of the device service to one method call request.
/// </summary>
/// <param name="Result">Kind of the reply.</param>
/// <param name="StatusCode">Server status code when <paramref name="Result"/> is <see cref="MethodCallResult.ServerStatus"/>, otherwise <c>null</c>.</param>
/// <param name="Reason">Rejection reason when <paramref name="Result"/> is <see cref="MethodCallResult.Rejected"/>, otherwise <c>null</c>.</param>
/// <param name="Outputs">Output arguments when <paramref name="Result"/> is <see cref="MethodCallResult.ServerStatus"/>, otherwise <c>null</c>.</param>
// SDS-JOB-46 — Body result, statusCode, reason, outputs
internal sealed record MethodCallResponse(MethodCallResult Result, uint? StatusCode, MethodCallRejectReason? Reason, IReadOnlyList<JsonNode?>? Outputs);

/// <summary>
/// Kind of a method call reply. The numbers are the wire values of <c>result</c>.
/// </summary>
// SDS-JOB-46 — Wire numbers of MethodCallResult
internal enum MethodCallResult
{
    /// <summary>The server returned a status code.</summary>
    ServerStatus = 0,

    /// <summary>The device service rejected the request without calling.</summary>
    Rejected = 1,

    /// <summary>The method may or may not have run.</summary>
    OutcomeUnknown = 2
}

/// <summary>
/// Why a method call request was rejected. The numbers are the wire values of <c>reason</c>.
/// </summary>
// SDS-JOB-46 — Wire numbers of MethodCallRejectReason
internal enum MethodCallRejectReason
{
    /// <summary>The device is not Connected.</summary>
    NotConnected = 0,

    /// <summary>The facet of the method is missing on the server.</summary>
    FacetMissing = 1,

    /// <summary>The method path does not resolve on the server.</summary>
    UnknownMethod = 2,

    /// <summary>An input argument cannot be converted.</summary>
    ConversionFailed = 3
}
