using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using EventFilterFactory = Scada.OpcUaDeviceService.OpcUa.Companion.EventFilterFactory;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Companion;

/// <summary>
/// The event filter of the event items of a companion profile.
/// </summary>
public sealed class EventFilterFactoryTests
{
    private readonly NamespaceTable _namespaces = new();

    public EventFilterFactoryTests()
    {
        _namespaces.GetIndexOrAppend("urn:test:machine");
        _namespaces.GetIndexOrAppend(EuromapIds.GeneralTypesNamespace);
    }

    private EventFilter Create() => EventFilterFactory.Create(Euromap77Profile.Instance, new HashSet<string>(), _namespaces);

    private NodeId[] OfTypes(IReadOnlySet<string> facets) => EventFilterFactory.Create(Euromap77Profile.Instance, facets, _namespaces)
        .WhereClause.Elements.Span.ToArray().Where(e => e.FilterOperator == FilterOperator.OfType).Select(OfTypeOperand).ToArray();

    private NodeId Id(ExpandedNodeId id) => ExpandedNodeId.ToNodeId(id, _namespaces);

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.3")]
    [Trait("Requirement", "FDS-EMAP-05.11")]
    [Trait("Requirement", "FDS-EMAP-05.12")]
    [Trait("Requirement", "SDS-CMP-101")]
    [Trait("Requirement", "SDS-EMAP-44")]
    [Trait("Requirement", "SDS-EMAP-45")]
    public void Listed_facets_add_the_OfType_elements_of_their_event_types()
    {
        var ofTypes = OfTypes(new HashSet<string> { EuromapIds.BasicFacet, EuromapIds.JobsFacet, EuromapIds.ProductionDatasetManagementFacet });

        NodeId[] facetTypes =
        [
            Id(EuromapIds.RequestJobListEventType), Id(EuromapIds.RequestCyclicJobListEventType), Id(EuromapIds.RequestCyclicJobWriteEventType),
            Id(EuromapIds.RequestProductionDatasetListEventType), Id(EuromapIds.RequestProductionDatasetReadEventType),
            Id(EuromapIds.RequestProductionDatasetWriteEventType)
        ];
        Assert.All(facetTypes, t => Assert.Contains(t, ofTypes));
        Assert.Equal(Euromap77Profile.Instance.EventTypes.Count + facetTypes.Length, ofTypes.Length);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.3")]
    [Trait("Requirement", "SDS-CMP-101")]
    public void Event_types_of_a_facet_the_server_lacks_are_left_out_of_the_filter()
    {
        var ofTypes = OfTypes(new HashSet<string> { EuromapIds.BasicFacet, EuromapIds.ProductionDatasetManagementFacet });

        Assert.DoesNotContain(Id(EuromapIds.RequestJobListEventType), ofTypes);
        Assert.DoesNotContain(Id(EuromapIds.RequestCyclicJobListEventType), ofTypes);
        Assert.DoesNotContain(Id(EuromapIds.RequestCyclicJobWriteEventType), ofTypes);
        Assert.Contains(Id(EuromapIds.RequestProductionDatasetReadEventType), ofTypes);
        Assert.All(Euromap77Profile.Instance.EventTypes, t => Assert.Contains(Id(t), ofTypes));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.2")]
    [Trait("Requirement", "SDS-CMP-59")]
    public void Where_clause_has_one_OfType_per_profile_event_type_combined_with_Or()
    {
        var elements = Create().WhereClause.Elements.Span.ToArray();

        var expected = Euromap77Profile.Instance.EventTypes.Select(t => ExpandedNodeId.ToNodeId(t, _namespaces)).ToHashSet();
        var ofTypes = elements.Where(e => e.FilterOperator == FilterOperator.OfType).ToArray();
        Assert.Equal(expected, ofTypes.Select(OfTypeOperand).ToHashSet());
        Assert.Equal(expected.Count, ofTypes.Length);
        Assert.Equal(expected.Count - 1, elements.Count(e => e.FilterOperator == FilterOperator.Or));
        Assert.Equal(FilterOperator.Or, elements[0].FilterOperator);
        Assert.All(ReachableFrom(elements, 0), e => Assert.Contains(e.FilterOperator, new[] { FilterOperator.Or, FilterOperator.OfType }));
        Assert.Equal(elements.Length, ReachableFrom(elements, 0).Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.13")]
    [Trait("Requirement", "SDS-CMP-60")]
    public void Select_clauses_are_EventId_EventType_Time_Severity_Message_SourceName_of_BaseEventType()
    {
        var select = Create().SelectClauses.Span.ToArray();

        string[] names = [BrowseNames.EventId, BrowseNames.EventType, BrowseNames.Time, BrowseNames.Severity, BrowseNames.Message, BrowseNames.SourceName];
        for (var i = 0; i < names.Length; i++)
        {
            Assert.Equal(ObjectTypeIds.BaseEventType, select[i].TypeDefinitionId);
            Assert.Equal(Attributes.Value, select[i].AttributeId);
            Assert.Equal(new QualifiedName(names[i]), Assert.Single(select[i].BrowsePath.Span.ToArray()));
        }

        Assert.Equal(EventFilterFactory.EventIdField, Array.IndexOf(names, BrowseNames.EventId));
        Assert.Equal(EventFilterFactory.SourceNameField, Array.IndexOf(names, BrowseNames.SourceName));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.1")]
    [Trait("Requirement", "SDS-CMP-62")]
    public void Seventh_select_clause_is_the_NodeId_attribute_of_the_condition_instance()
    {
        var select = Create().SelectClauses.Span.ToArray();

        var condition = select[EventFilterFactory.ConditionIdField];
        Assert.Equal(6, EventFilterFactory.ConditionIdField);
        Assert.Equal(ObjectTypeIds.ConditionType, condition.TypeDefinitionId);
        Assert.Equal(Attributes.NodeId, condition.AttributeId);
        Assert.Equal(0, condition.BrowsePath.Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.8")]
    [Trait("Requirement", "SDS-CMP-199")]
    public void ActiveState_Id_of_AlarmConditionType_and_Retain_of_ConditionType_follow_the_condition_NodeId()
    {
        var select = Create().SelectClauses.Span.ToArray();

        Assert.Equal(9, select.Length);
        var active = select[EventFilterFactory.ActiveStateIdField];
        Assert.Equal(7, EventFilterFactory.ActiveStateIdField);
        Assert.Equal(ObjectTypeIds.AlarmConditionType, active.TypeDefinitionId);
        Assert.Equal(Attributes.Value, active.AttributeId);
        Assert.Equal([new QualifiedName(BrowseNames.ActiveState), new QualifiedName(BrowseNames.Id)], active.BrowsePath.Span.ToArray());
        var retain = select[EventFilterFactory.RetainField];
        Assert.Equal(8, EventFilterFactory.RetainField);
        Assert.Equal(ObjectTypeIds.ConditionType, retain.TypeDefinitionId);
        Assert.Equal(Attributes.Value, retain.AttributeId);
        Assert.Equal(new QualifiedName(BrowseNames.Retain), Assert.Single(retain.BrowsePath.Span.ToArray()));
    }

    private static NodeId OfTypeOperand(ContentFilterElement element)
    {
        Assert.True(Assert.Single(element.FilterOperands.Span.ToArray()).TryGetValue(out LiteralOperand? literal));
        Assert.True(literal!.Value.TryGetValue(out NodeId id));
        return id;
    }

    private static List<ContentFilterElement> ReachableFrom(ContentFilterElement[] elements, int index)
    {
        var found = new List<ContentFilterElement> { elements[index] };
        foreach (var operand in elements[index].FilterOperands.Span)
        {
            if (operand.TryGetValue(out ElementOperand? element) && element is not null)
            {
                found.AddRange(ReachableFrom(elements, (int)element.Index));
            }
        }

        return found;
    }
}
