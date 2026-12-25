using Opc.Ua;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// View service boundary fake: answers Browse with <see cref="Children"/> and TranslateBrowsePathsToNodeIds with <see cref="Translation"/>,
/// and records the requests. A node in <see cref="ChildrenOf"/> is browsed and translated over that address space model instead.
/// A Browse of HasComponent answers only the children whose reference is HasComponent or HasOrderedComponent, a Browse of HasProperty only HasProperty children.
/// Any other service throws, so a test notices an unexpected call.
/// </summary>
public sealed class FakeViewServices : IViewServiceSetClientMethods
{
    public List<ReferenceDescription> Children { get; } = [];

    /// <summary>Address space model: the hierarchical children of each node.</summary>
    public Dictionary<NodeId, List<ReferenceDescription>> ChildrenOf { get; } = [];

    public BrowsePathResult Translation { get; set; } = new() { StatusCode = StatusCodes.BadNoMatch };

    public List<BrowseDescription> Browsed { get; } = [];

    public List<BrowsePath> Translated { get; } = [];

    /// <summary>Exception that Browse throws instead of answering, or <c>null</c>.</summary>
    public Exception? BrowseFailure { get; set; }

    public static ReferenceDescription Child(string name, ushort namespaceIndex, NodeId nodeId)
        => new() { BrowseName = new QualifiedName(name, namespaceIndex), NodeId = nodeId };

    public static BrowsePathResult Targets(params NodeId[] targets)
        => new() { StatusCode = StatusCodes.Good, Targets = targets.Select(t => new BrowsePathTarget { TargetId = t, RemainingPathIndex = uint.MaxValue }).ToArray() };

    /// <summary>Awaited before each Browse answers, with the request's cancellation token, or <c>null</c> to answer at once.</summary>
    public Func<CancellationToken, Task>? BeforeBrowse { get; set; }

    public ValueTask<BrowseResponse> BrowseAsync(RequestHeader? requestHeader, ViewDescription? view, uint requestedMaxReferencesPerNode,
        ArrayOf<BrowseDescription> nodesToBrowse, CancellationToken ct)
        => BeforeBrowse is { } before ? BrowseAfterAsync(before, nodesToBrowse, ct) : ValueTask.FromResult(Browse(nodesToBrowse));

    private async ValueTask<BrowseResponse> BrowseAfterAsync(Func<CancellationToken, Task> before, ArrayOf<BrowseDescription> nodesToBrowse,
        CancellationToken ct)
    {
        await before(ct);
        return Browse(nodesToBrowse);
    }

    private BrowseResponse Browse(ArrayOf<BrowseDescription> nodesToBrowse)
    {
        lock (Browsed)
        {
            Browsed.AddRange(nodesToBrowse.Span);
        }

        if (BrowseFailure is { } failure)
        {
            throw failure;
        }

        var results = nodesToBrowse.Span.ToArray().Select(d => new BrowseResult
        {
            StatusCode = StatusCodes.Good,
            References = Filter(d, ChildrenOf.TryGetValue(d.NodeId, out var children) ? children : Children)
        });
        return new BrowseResponse { Results = results.ToArray() };
    }

    private static ReferenceDescription[] Filter(BrowseDescription description, List<ReferenceDescription> children)
        => description.ReferenceTypeId == ReferenceTypeIds.HasComponent
            ? children.Where(c => c.ReferenceTypeId == ReferenceTypeIds.HasComponent || c.ReferenceTypeId == ReferenceTypeIds.HasOrderedComponent).ToArray()
            : description.ReferenceTypeId == ReferenceTypeIds.HasProperty
                ? children.Where(c => c.ReferenceTypeId == ReferenceTypeIds.HasProperty).ToArray()
                : children.ToArray();

    public ValueTask<TranslateBrowsePathsToNodeIdsResponse> TranslateBrowsePathsToNodeIdsAsync(RequestHeader? requestHeader,
        ArrayOf<BrowsePath> browsePaths, CancellationToken ct)
    {
        Translated.AddRange(browsePaths.Span);
        var results = browsePaths.Span.ToArray().Select(p => ChildrenOf.ContainsKey(p.StartingNode) ? Walk(p) : Translation);
        return ValueTask.FromResult(new TranslateBrowsePathsToNodeIdsResponse { Results = results.ToArray() });
    }

    private BrowsePathResult Walk(BrowsePath path)
    {
        var node = path.StartingNode;
        foreach (var element in path.RelativePath.Elements.Span)
        {
            var next = ChildrenOf.GetValueOrDefault(node)?.FirstOrDefault(c => c.BrowseName == element.TargetName);
            if (next is null)
            {
                return new BrowsePathResult { StatusCode = StatusCodes.BadNoMatch };
            }

            node = (NodeId)next.NodeId;
        }

        return Targets(node);
    }

    public ValueTask<BrowseNextResponse> BrowseNextAsync(RequestHeader? requestHeader, bool releaseContinuationPoints,
        ArrayOf<ByteString> continuationPoints, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<RegisterNodesResponse> RegisterNodesAsync(RequestHeader? requestHeader, ArrayOf<NodeId> nodesToRegister,
        CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<UnregisterNodesResponse> UnregisterNodesAsync(RequestHeader? requestHeader, ArrayOf<NodeId> nodesToUnregister,
        CancellationToken ct) => throw new NotSupportedException();
}
