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

    private object? OnCall(MethodInfo method, object?[] args) => method.Name switch
    {
        nameof(INodeCache.IsTypeOfAsync) when args[0] is NodeId sub && args[1] is NodeId super
            => ValueTask.FromResult(_types.IsTypeOf(sub, super)),
        nameof(INodeCache.GetNodeAsync) when args[0] is NodeId node
            => ValueTask.FromResult<INode>(new Node { NodeId = node, BrowseName = Names[node] }),
        _ => throw new NotSupportedException(method.Name)
    };
}
