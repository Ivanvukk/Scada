using Opc.Ua;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Decoded server-defined structure, as the complex type system delivers it in an ExtensionObject body.
/// </summary>
internal sealed class FakeStructure(params (string Name, Variant Value)[] fields) : IEncodeable, IStructure
{
    public ExpandedNodeId TypeId => ExpandedNodeId.Null;

    public ExpandedNodeId BinaryEncodingId => ExpandedNodeId.Null;

    public ExpandedNodeId XmlEncodingId => ExpandedNodeId.Null;

    public void Encode(IEncoder encoder) => throw new NotSupportedException();

    public void Decode(IDecoder decoder) => throw new NotSupportedException();

    public bool IsEqual(IEncodeable? encodeable) => ReferenceEquals(this, encodeable);

    public object Clone() => this;

    public IReadOnlyList<IStructureField> GetFields() => fields.Select(f => (IStructureField)new Field(f.Name)).ToList();

    public Variant this[int index]
    {
        get => fields[index].Value;
        set => fields[index].Value = value;
    }

    public Variant this[string name]
    {
        get => fields.First(f => f.Name == name).Value;
        set => throw new NotSupportedException();
    }

    /// <summary>Wraps this structure in an ExtensionObject, as a server value arrives.</summary>
    public ExtensionObject ToExtensionObject() => new(this);

    private sealed record Field(string Name) : IStructureField
    {
        public TypeInfo TypeInfo => TypeInfo.Unknown;

        public bool IsOptional => false;
    }
}
