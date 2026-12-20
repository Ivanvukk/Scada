using Opc.Ua;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// View service boundary fake: answers Browse with <see cref="Children"/> and TranslateBrowsePathsToNodeIds with <see cref="Translation"/>,
/// and records the requests. Any other service throws, so a test notices an unexpected call.
/// </summary>
public sealed class FakeViewServices : IViewServiceSetClientMethods
{
    public List<ReferenceDescription> Children { get; } = [];

    public BrowsePathResult Translation { get; set; } = new() { StatusCode = StatusCodes.BadNoMatch };

    public List<BrowseDescription> Browsed { get; } = [];

    public List<BrowsePath> Translated { get; } = [];

    public static ReferenceDescription Child(string name, ushort namespaceIndex, NodeId nodeId)
        => new() { BrowseName = new QualifiedName(name, namespaceIndex), NodeId = nodeId };

    public static BrowsePathResult Targets(params NodeId[] targets)
        => new() { StatusCode = StatusCodes.Good, Targets = targets.Select(t => new BrowsePathTarget { TargetId = t, RemainingPathIndex = uint.MaxValue }).ToArray() };

    public ValueTask<BrowseResponse> BrowseAsync(RequestHeader? requestHeader, ViewDescription? view, uint requestedMaxReferencesPerNode,
        ArrayOf<BrowseDescription> nodesToBrowse, CancellationToken ct)
    {
        Browsed.AddRange(nodesToBrowse.Span);
        return ValueTask.FromResult(new BrowseResponse { Results = new[] { new BrowseResult { StatusCode = StatusCodes.Good, References = Children.ToArray() } } });
    }

    public ValueTask<TranslateBrowsePathsToNodeIdsResponse> TranslateBrowsePathsToNodeIdsAsync(RequestHeader? requestHeader,
        ArrayOf<BrowsePath> browsePaths, CancellationToken ct)
    {
        Translated.AddRange(browsePaths.Span);
        return ValueTask.FromResult(new TranslateBrowsePathsToNodeIdsResponse { Results = new[] { Translation } });
    }

    public ValueTask<BrowseNextResponse> BrowseNextAsync(RequestHeader? requestHeader, bool releaseContinuationPoints,
        ArrayOf<ByteString> continuationPoints, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<RegisterNodesResponse> RegisterNodesAsync(RequestHeader? requestHeader, ArrayOf<NodeId> nodesToRegister,
        CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<UnregisterNodesResponse> UnregisterNodesAsync(RequestHeader? requestHeader, ArrayOf<NodeId> nodesToUnregister,
        CancellationToken ct) => throw new NotSupportedException();
}
