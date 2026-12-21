using System.Reflection;
using Opc.Ua;
using Opc.Ua.Client;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Node cache boundary fake: answers <c>IsTypeOfAsync</c> from a synchronous <see cref="ITypeTable"/> and <c>GetNodeAsync</c>
/// from <see cref="Names"/>. Any other member throws, so a test notices an unexpected call.
/// </summary>
internal sealed class FakeNodeCache
{
    private readonly ITypeTable _types;

    public FakeNodeCache(ITypeTable types)
    {
        _types = types;
        Cache = InterfaceProxy.Create<INodeCache>(OnCall);
    }

    /// <summary>The node cache handed to the session.</summary>
    public INodeCache Cache { get; }

    /// <summary>BrowseName of each node that <c>GetNodeAsync</c> returns.</summary>
    public Dictionary<NodeId, QualifiedName> Names { get; } = [];

    /// <summary>When set, the first <c>GetNodeAsync</c> call waits for this task before it answers.</summary>
    public Task? FirstGetNodeDelay { get; set; }

    private int _getNodeCalls;

    private object? OnCall(MethodInfo method, object?[] args) => method.Name switch
    {
        nameof(INodeCache.IsTypeOfAsync) when args[0] is NodeId sub && args[1] is NodeId super
            => ValueTask.FromResult(_types.IsTypeOf(sub, super)),
        nameof(INodeCache.GetNodeAsync) when args[0] is NodeId node => GetNode(node),
        _ => throw new NotSupportedException(method.Name)
    };

    private ValueTask<INode> GetNode(NodeId node)
    {
        INode result = new Node { NodeId = node, BrowseName = Names[node] };
        return Interlocked.Increment(ref _getNodeCalls) == 1 && FirstGetNodeDelay is { } delay
            ? new ValueTask<INode>(delay.ContinueWith(_ => result, TaskScheduler.Default))
            : ValueTask.FromResult(result);
    }
}
