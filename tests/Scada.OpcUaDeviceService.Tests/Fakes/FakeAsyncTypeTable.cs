using Opc.Ua;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Node cache type tree fake: answers <c>IsTypeOfAsync</c> from a synchronous <see cref="ITypeTable"/>.
/// Any other member throws, so a test notices an unexpected call.
/// </summary>
public sealed class FakeAsyncTypeTable(ITypeTable types) : IAsyncTypeTable
{
    public ValueTask<bool> IsTypeOfAsync(NodeId subTypeId, NodeId superTypeId, CancellationToken ct)
        => ValueTask.FromResult(types.IsTypeOf(subTypeId, superTypeId));

    public ValueTask<bool> IsTypeOfAsync(ExpandedNodeId subTypeId, ExpandedNodeId superTypeId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<bool> IsKnownAsync(ExpandedNodeId typeId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<bool> IsKnownAsync(NodeId typeId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<NodeId> FindSuperTypeAsync(ExpandedNodeId typeId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<NodeId> FindSuperTypeAsync(NodeId typeId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<ArrayOf<NodeId>> FindSubTypesAsync(ExpandedNodeId typeId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<QualifiedName> FindReferenceTypeNameAsync(NodeId referenceTypeId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<NodeId> FindReferenceTypeAsync(QualifiedName browseName, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<bool> IsEncodingOfAsync(ExpandedNodeId encodingId, ExpandedNodeId datatypeId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<bool> IsEncodingForAsync(NodeId expectedTypeId, ExtensionObject value, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<bool> IsEncodingForAsync(NodeId expectedTypeId, Variant value, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<NodeId> FindDataTypeIdAsync(ExpandedNodeId encodingId, CancellationToken ct) => throw new NotSupportedException();

    public ValueTask<NodeId> FindDataTypeIdAsync(NodeId encodingId, CancellationToken ct) => throw new NotSupportedException();
}
