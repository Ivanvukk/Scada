using System.Text.Json.Nodes;
using Opc.Ua;
using Opc.Ua.Client;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Calling;

/// <summary>
/// Calls the method that a method call request names on the server of the current session and replies the server result.
/// </summary>
public sealed class MethodCallHandler(OpcUaDeviceWorker worker, TimeProvider timeProvider, ILogger<MethodCallHandler> logger) : IDisposable
{
    /// <summary>
    /// Time after the receipt of a request at which a request without a server result is replied to.
    /// </summary>
    // SDS-CMP-79 — Call cutoff 4500 ms after receipt
    internal static readonly TimeSpan CallCutoff = TimeSpan.FromMilliseconds(4500);

    private readonly CancellationTokenSource _stopping = new();

    /// <summary>
    /// Handles one received method call request. Returns at once: the reply follows through <paramref name="reply"/>.
    /// </summary>
    /// <param name="request">Received method call request.</param>
    /// <param name="reply">Sends the reply of the request. Never throws.</param>
    public void Handle(MethodCallRequest request, Func<MethodCallResponse, Task> reply)
    {
        var call = new ReplyOnce<MethodCallResponse>(reply);
        // SDS-CMP-79 — Call cutoff starts at the receipt
        call.SetCutoff(timeProvider.CreateTimer(OnCutoff, call, CallCutoff, Timeout.InfiniteTimeSpan));

        // SDS-CMP-81 — Device not Connected
        if (worker.State != DeviceState.Connected || worker.Connection is not { } connection || connection.Session is not { } session)
        {
            Reply(call, Rejected(MethodCallRejectReason.NotConnected));
            return;
        }

        _ = HandleAsync(connection, session, request, call, _stopping.Token);
    }

    private async Task HandleAsync(IOpcUaConnection connection, ISession session, MethodCallRequest request, ReplyOnce<MethodCallResponse> call,
        CancellationToken cancellationToken)
    {
        MethodCallResponse response;
        // SDS-OPC-141 — A failed call is logged, the cutoff replies
        try
        {
            var converter = new ArgumentConverter(session.Factory, session.TypeTree, session.NamespaceUris);
            response = await CallAsync(session, session, session, session.NamespaceUris, converter, request,
                objectPath => MissingFacet(connection, objectPath), cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Calling method {MethodName} of {InterfaceName} object {ObjectPath} failed", request.MethodName, request.InterfaceName,
                request.ObjectPath);
            return;
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // SDS-CMP-80 — Result after the cutoff is not replied again
        if (call.TryReply(response))
        {
            call.StopCutoff();
            return;
        }

        // SDS-CMP-143 — Server result after the cutoff replied outcome unknown
        if (response is { Result: MethodCallResult.ServerStatus, StatusCode: { } statusCode })
        {
            OpcUaLog.LateCallResult(logger, worker.DeviceName ?? string.Empty, request.InterfaceName, request.ObjectPath ?? string.Empty, request.MethodName, new StatusCode(statusCode));
        }
    }

    // SDS-CMP-99, SDS-CMP-102 — Missing facet of the session, logged
    private ProfileFacet? MissingFacet(IOpcUaConnection connection, IReadOnlyList<(string? NamespaceUri, string Name)> objectPath)
    {
        var facet = connection.MissingFacet(objectPath);
        if (facet is not null)
        {
            OpcUaLog.FacetMissing(logger, worker.DeviceName ?? string.Empty, facet.Uri);
        }

        return facet;
    }

    private static void Reply(ReplyOnce<MethodCallResponse> call, MethodCallResponse response)
    {
        if (call.TryReply(response))
        {
            call.StopCutoff();
        }
    }

    // SDS-CMP-80 — Outcome unknown at the cutoff unless replied first
    private static void OnCutoff(object? state)
    {
        var call = (ReplyOnce<MethodCallResponse>)state!;
        call.StopCutoff();
        call.TryReply(new MethodCallResponse(MethodCallResult.OutcomeUnknown, null, null, null));
    }

    private static MethodCallResponse Rejected(MethodCallRejectReason reason) => new(MethodCallResult.Rejected, null, reason, null);

    /// <summary>
    /// Resolves the object and the method of a request, converts its inputs, and calls the method once.
    /// </summary>
    /// <param name="views">View services of the session.</param>
    /// <param name="attributes">Attribute services of the session.</param>
    /// <param name="methods">Method services of the session.</param>
    /// <param name="namespaceUris">Namespace table of the session.</param>
    /// <param name="converter">Input argument converter of the session.</param>
    /// <param name="request">Method call request.</param>
    /// <param name="missingFacet">Returns the missing facet of a parsed object path, or <c>null</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reply with the server result or the rejection.</returns>
    // SDS-CMP-72 — Method call from the browse path resolution
    internal static async Task<MethodCallResponse> CallAsync(IViewServiceSetClientMethods views, IAttributeServiceSetClientMethods attributes,
        IMethodServiceSetClientMethods methods, NamespaceTable namespaceUris, ArgumentConverter converter, MethodCallRequest request,
        Func<IReadOnlyList<(string? NamespaceUri, string Name)>, ProfileFacet?> missingFacet, CancellationToken cancellationToken)
    {
        string interfaceName;
        IReadOnlyList<(string? NamespaceUri, string Name)> elements;
        try
        {
            // SDS-CMP-72, SDS-CMP-73 — Object path and method BrowseName under the Interface
            (interfaceName, elements) = TagAddressResolver.ParseBrowsePathAddress(MethodAddress(request));
        }
        // SDS-CMP-84 — Unparsable method path rejected with UnknownMethod, no call
        catch (FormatException)
        {
            return Rejected(MethodCallRejectReason.UnknownMethod);
        }

        var objectElements = elements.Take(elements.Count - 1).ToList();
        // SDS-CMP-99 — Missing facet rejected with FacetMissing, no call
        if (missingFacet(objectElements) is not null)
        {
            return Rejected(MethodCallRejectReason.FacetMissing);
        }

        var objectId = await NodeReader.ResolveBrowsePathAsync(views, namespaceUris, interfaceName, objectElements, cancellationToken);
        var methodId = await NodeReader.ResolveBrowsePathAsync(views, namespaceUris, interfaceName, elements, cancellationToken);
        // SDS-CMP-84 — Unresolved method path rejected with UnknownMethod, no call
        if (objectId.IsNull || methodId.IsNull)
        {
            return Rejected(MethodCallRejectReason.UnknownMethod);
        }

        // SDS-CMP-74, SDS-CMP-85 — Unconvertible input rejected with ConversionFailed, no call
        if (await converter.ConvertAsync(views, attributes, methodId, request.Inputs ?? [], cancellationToken) is not { } inputArguments)
        {
            return Rejected(MethodCallRejectReason.ConversionFailed);
        }

        var call = new CallMethodRequest { ObjectId = objectId, MethodId = methodId, InputArguments = inputArguments };
        // SDS-CMP-72, SDS-CMP-82 — One CallMethodRequest in exactly one CallAsync, no retry
        var response = await methods.CallAsync(null!, new[] { call }, cancellationToken);
        var result = response.Results[0];

        // SDS-CMP-77, SDS-CMP-140 — Outputs as JSON, null when not convertible
        var outputs = new List<JsonNode?>(result.OutputArguments.Count);
        foreach (var output in result.OutputArguments.Span)
        {
            outputs.Add(TagValueConverter.TryToJson(output, out var node) ? node : null);
        }

        // SDS-CMP-78 — Server status code with result ServerStatus
        return MethodCallResponse.ServerStatus(result.StatusCode.Code, outputs);
    }

    // SDS-CMP-73 — imm=<interface>/<object path>/<method name>
    private static string MethodAddress(MethodCallRequest request) => string.IsNullOrEmpty(request.ObjectPath)
        ? string.Concat(TagAddressResolver.BrowsePathPrefix, request.InterfaceName, "/", request.MethodName)
        : string.Concat(TagAddressResolver.BrowsePathPrefix, request.InterfaceName, "/", request.ObjectPath, "/", request.MethodName);

    /// <inheritdoc />
    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }
}
