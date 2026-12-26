using Opc.Ua;
using Opc.Ua.Client.ComplexTypes;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Server-defined data types in namespace 2 of <see cref="FakeMethodSession"/>, built with the complex type builder of the SDK
/// as the complex type system builds them for a session: the enumeration Mode, the structure Inner { X: Int32 }, and the
/// structure Job { Name: String, Count: UInt16, Mode: Mode, Inner: Inner, Values: Double[], When: DateTime, Data: ByteString }.
/// </summary>
internal static class ComplexTypeFixtures
{
    public static NodeId Mode { get; } = new(6000u, 2);

    public static NodeId Inner { get; } = new(6001u, 2);

    public static NodeId Job { get; } = new(6002u, 2);

    /// <summary>A structure data type that no encodeable type is registered for.</summary>
    public static NodeId Unregistered { get; } = new(6003u, 2);

    private static readonly Lazy<(IEncodeableType Inner, IEncodeableType Job)> Types = new(Build);

    public static IEncodeableType InnerType => Types.Value.Inner;

    public static IEncodeableType JobType => Types.Value.Job;

    /// <summary>Registers the structure types in a session's factory and the data types in its type tree.</summary>
    public static void Register(IEncodeableFactory factory, TypeTable typeTree)
    {
        // The complex type system registers each type by its namespace URI, not by the index of the session
        factory.Builder
            .AddEncodeableType(new ExpandedNodeId(Inner, FakeMethodSession.ServerNamespace), InnerType)
            .AddEncodeableType(new ExpandedNodeId(Job, FakeMethodSession.ServerNamespace), JobType)
            .Commit();
        typeTree.AddSubtype(Mode, DataTypeIds.Enumeration);
        typeTree.AddSubtype(Inner, DataTypeIds.Structure);
        typeTree.AddSubtype(Job, DataTypeIds.Structure);
        typeTree.AddSubtype(Unregistered, DataTypeIds.Structure);
    }

    /// <summary>A Job value with every field set, as a server sends it.</summary>
    public static IStructure NewJob(string name, ushort count, int mode, int x, double[] values, DateTime when, byte[] data)
    {
        var inner = (IStructure)InnerType.CreateInstance();
        inner[0] = Variant.From(x);
        var job = (IStructure)JobType.CreateInstance();
        job[0] = Variant.From(name);
        job[1] = Variant.From(count);
        job[2] = Variant.From(mode);
        job[3] = Variant.From(new ExtensionObject((IEncodeable)inner, false));
        job[4] = Variant.From((ArrayOf<double>)values);
        job[5] = Variant.From(DateTimeUtc.From(when));
        job[6] = Variant.From(ByteString.From(data));
        return job;
    }

    private static (IEncodeableType Inner, IEncodeableType Job) Build()
    {
        var builder = new ComplexTypeBuilderFactory(FakeMethodSession.ServerNamespace).Create(FakeMethodSession.ServerNamespace, 2, "ArgumentTests");
        var mode = builder.AddEnumType(new QualifiedName("Mode", 2), new EnumDefinition
        {
            Fields = new[] { new EnumField { Name = "Off", Value = 0 }, new EnumField { Name = "On", Value = 1 } }
        });
        var inner = Structure(builder, "Inner", Inner, 6101u, [(Field("X", DataTypeIds.Int32), TypeInfo.GetSystemType(BuiltInType.Int32))]);
        var job = Structure(builder, "Job", Job, 6102u,
        [
            (Field("Name", DataTypeIds.String), TypeInfo.GetSystemType(BuiltInType.String)),
            (Field("Count", DataTypeIds.UInt16), TypeInfo.GetSystemType(BuiltInType.UInt16)),
            (Field("Mode", Mode), mode),
            (Field("Inner", Inner), inner),
            (Field("Values", DataTypeIds.Double, ValueRanks.OneDimension), TypeInfo.GetSystemType(BuiltInType.Double)),
            (Field("When", DataTypeIds.DateTime), TypeInfo.GetSystemType(BuiltInType.DateTime)),
            (Field("Data", DataTypeIds.ByteString), TypeInfo.GetSystemType(BuiltInType.ByteString))
        ]);
        return (inner, job);
    }

    private static StructureField Field(string name, NodeId dataType, int valueRank = ValueRanks.Scalar)
        => new() { Name = name, DataType = dataType, ValueRank = valueRank };

    private static IEncodeableType Structure(IComplexTypeBuilder builder, string name, NodeId typeId, uint encodingId, (StructureField Field, IType Type)[] fields)
    {
        var definition = new StructureDefinition
        {
            StructureType = StructureType.Structure,
            BaseDataType = DataTypeIds.Structure,
            DefaultEncodingId = new NodeId(encodingId, 2),
            Fields = fields.Select(f => f.Field).ToArray()
        };
        var fieldBuilder = builder.AddStructuredType(new QualifiedName(name, 2), definition);
        fieldBuilder.AddTypeIdAttribute(new ExpandedNodeId(typeId), new ExpandedNodeId(new NodeId(encodingId, 2)), ExpandedNodeId.Null);
        for (var i = 0; i < fields.Length; i++)
        {
            fieldBuilder.AddField(fields[i].Field, fields[i].Type, i + 1, false);
        }

        return fieldBuilder.CreateType();
    }
}
