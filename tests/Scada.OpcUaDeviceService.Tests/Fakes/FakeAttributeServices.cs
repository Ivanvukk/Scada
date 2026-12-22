using Opc.Ua;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Attribute service boundary fake: answers Read of the Value attribute from <see cref="Values"/>, with BadNodeIdUnknown for
/// any other node, and records the requests. A read of another attribute found in <see cref="AttributeValues"/> is answered from there. Any other service throws, so a test notices an unexpected call.
/// </summary>
public sealed class FakeAttributeServices : IAttributeServiceSetClientMethods
{
    public Dictionary<NodeId, DataValue> Values { get; } = [];

    /// <summary>Values of attributes other than Value, by node and attribute id.</summary>
    public Dictionary<(NodeId Node, uint AttributeId), DataValue> AttributeValues { get; } = [];

    public List<ReadValueId> Reads { get; } = [];

    public ValueTask<ReadResponse> ReadAsync(RequestHeader? requestHeader, double maxAge, TimestampsToReturn timestampsToReturn,
        ArrayOf<ReadValueId> nodesToRead, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Reads.AddRange(nodesToRead.Span);
        var results = nodesToRead.Span.ToArray().Select(r => AttributeValues.TryGetValue((r.NodeId, r.AttributeId), out var attribute) ? attribute
            : Values.TryGetValue(r.NodeId, out var value) ? value : DataValue.FromStatusCode(StatusCodes.BadNodeIdUnknown));
        return ValueTask.FromResult(new ReadResponse { Results = results.ToArray() });
    }

    public ValueTask<HistoryReadResponse> HistoryReadAsync(RequestHeader? requestHeader, ExtensionObject historyReadDetails,
        TimestampsToReturn timestampsToReturn, bool releaseContinuationPoints, ArrayOf<HistoryReadValueId> nodesToRead,
        CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<WriteResponse> WriteAsync(RequestHeader? requestHeader, ArrayOf<WriteValue> nodesToWrite, CancellationToken ct)
        => throw new NotSupportedException();

    public ValueTask<HistoryUpdateResponse> HistoryUpdateAsync(RequestHeader? requestHeader, ArrayOf<ExtensionObject> historyUpdateDetails,
        CancellationToken ct) => throw new NotSupportedException();
}
