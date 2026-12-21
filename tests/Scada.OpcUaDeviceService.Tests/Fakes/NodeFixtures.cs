using Opc.Ua;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Namespace tables, nodes, and service fakes shared by the tests that read nodes for the tags of a session.
/// </summary>
internal static class NodeFixtures
{
    internal const string MachineNamespace = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/";

    internal static NamespaceTable NamespacesWith(int extraBefore)
    {
        var table = new NamespaceTable();
        for (var i = 0; i < extraBefore; i++)
        {
            table.GetIndexOrAppend($"urn:other:{i}");
        }

        table.GetIndexOrAppend(MachineNamespace);
        return table;
    }

    internal static readonly NodeId KindNode = new("Machine.Value", 1);
    internal static readonly NodeId KindProperty = new("Machine.Value.Property", 1);

    internal static (FakeViewServices Views, FakeAttributeServices Attributes) KindServices(NodeId? variableType = null)
    {
        var views = new FakeViewServices();
        if (variableType is not null)
        {
            views.Children.Add(new ReferenceDescription { NodeId = (ExpandedNodeId)variableType.Value, BrowseName = new QualifiedName("Type") });
        }

        return (views, new FakeAttributeServices());
    }

    // Standard analog VariableType hierarchy: AnalogItemType and AnalogUnitType are subtypes of BaseAnalogType.
    internal static readonly FakeAsyncTypeTable AnalogTypes = CreateAnalogTypes();

    private static FakeAsyncTypeTable CreateAnalogTypes()
    {
        var types = new TypeTable(new NamespaceTable());
        types.AddSubtype(VariableTypeIds.BaseDataVariableType, NodeId.Null);
        types.AddSubtype(VariableTypeIds.DataItemType, VariableTypeIds.BaseDataVariableType);
        types.AddSubtype(VariableTypeIds.BaseAnalogType, VariableTypeIds.DataItemType);
        types.AddSubtype(VariableTypeIds.AnalogItemType, VariableTypeIds.BaseAnalogType);
        types.AddSubtype(VariableTypeIds.AnalogUnitType, VariableTypeIds.BaseAnalogType);
        types.AddSubtype(VariableTypeIds.TwoStateDiscreteType, VariableTypeIds.DataItemType);
        return new FakeAsyncTypeTable(types);
    }

    internal static readonly NodeId UnitsProperty = new("Machine.Value.EngineeringUnits", 1);
    internal static readonly NodeId RangeProperty = new("Machine.Value.EURange", 1);

    // The HasTypeDefinition browse returns the first reference, the property translation walks the rest by BrowseName.
    internal static (FakeViewServices Views, FakeAttributeServices Attributes) AnalogServices(NodeId? variableType = null)
    {
        var views = new FakeViewServices();
        views.ChildrenOf[KindNode] =
        [
            new ReferenceDescription { NodeId = (ExpandedNodeId)(variableType ?? VariableTypeIds.AnalogItemType), BrowseName = new QualifiedName("Type") },
            FakeViewServices.Child("EngineeringUnits", 0, UnitsProperty),
            FakeViewServices.Child("EURange", 0, RangeProperty)
        ];
        return (views, new FakeAttributeServices());
    }
}
