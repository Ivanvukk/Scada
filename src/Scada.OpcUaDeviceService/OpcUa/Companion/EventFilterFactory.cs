using Opc.Ua;

namespace Scada.OpcUaDeviceService.OpcUa.Companion;

/// <summary>
/// Builds the event filter of the event items of a companion profile.
/// </summary>
internal static class EventFilterFactory
{
    /// <summary>Index of the EventId field in the selected event fields.</summary>
    internal const int EventIdField = 0;

    /// <summary>Index of the EventType field in the selected event fields.</summary>
    internal const int EventTypeField = 1;

    /// <summary>Index of the Time field in the selected event fields.</summary>
    internal const int TimeField = 2;

    /// <summary>Index of the Severity field in the selected event fields.</summary>
    internal const int SeverityField = 3;

    /// <summary>Index of the Message field in the selected event fields.</summary>
    internal const int MessageField = 4;

    /// <summary>Index of the SourceName field in the selected event fields.</summary>
    internal const int SourceNameField = 5;

    /// <summary>Index of the NodeId of the condition instance in the selected event fields.</summary>
    internal const int ConditionIdField = 6;

    /// <summary>Index of the ActiveState/Id field of AlarmConditionType in the selected event fields.</summary>
    // SDS-CMP-199 — ActiveState/Id field index 7
    internal const int ActiveStateIdField = 7;

    /// <summary>Index of the Retain field of ConditionType in the selected event fields.</summary>
    // SDS-CMP-199 — Retain field index 8
    internal const int RetainField = 8;

    /// <summary>
    /// Creates the event filter of the event types of a profile.
    /// </summary>
    /// <param name="profile">Companion profile whose event types are requested.</param>
    /// <param name="facets">Facet set of the server: the event types of a facet it lacks are not requested.</param>
    /// <param name="namespaceUris">Namespace table of the session.</param>
    /// <returns>A filter whose fields are in the order of the field index constants.</returns>
    // SDS-CMP-101 — Takes the facet set
    internal static EventFilter Create(CompanionProfile profile, IReadOnlySet<string> facets, NamespaceTable namespaceUris)
    {
        var filter = new EventFilter();
        // SDS-CMP-60 — EventId, EventType, Time, Severity, Message, SourceName of BaseEventType
        filter.AddSelectClause(ObjectTypeIds.BaseEventType, new QualifiedName(BrowseNames.EventId));
        filter.AddSelectClause(ObjectTypeIds.BaseEventType, new QualifiedName(BrowseNames.EventType));
        filter.AddSelectClause(ObjectTypeIds.BaseEventType, new QualifiedName(BrowseNames.Time));
        filter.AddSelectClause(ObjectTypeIds.BaseEventType, new QualifiedName(BrowseNames.Severity));
        filter.AddSelectClause(ObjectTypeIds.BaseEventType, new QualifiedName(BrowseNames.Message));
        filter.AddSelectClause(ObjectTypeIds.BaseEventType, new QualifiedName(BrowseNames.SourceName));
        // SDS-CMP-62 — NodeId attribute of the condition instance
        filter.AddSelectClause(ObjectTypeIds.ConditionType, string.Empty, Attributes.NodeId);
        // SDS-CMP-199 — ActiveState/Id of AlarmConditionType, then Retain of ConditionType
        filter.AddSelectClause(ObjectTypeIds.AlarmConditionType, BrowseNames.ActiveState + "/" + BrowseNames.Id, Attributes.Value);
        filter.AddSelectClause(ObjectTypeIds.ConditionType, new QualifiedName(BrowseNames.Retain));
        filter.WhereClause = WhereClause(profile, facets, namespaceUris);
        return filter;
    }

    // SDS-CMP-59 — One OfType per profile event type, combined with Or
    private static ContentFilter WhereClause(CompanionProfile profile, IReadOnlySet<string> facets, NamespaceTable namespaceUris)
    {
        var where = new ContentFilter();
        ContentFilterElement? combined = null;
        foreach (var eventType in RequestedEventTypes(profile, facets))
        {
            var ofType = where.Push(FilterOperator.OfType, Variant.From(ExpandedNodeId.ToNodeId(eventType, namespaceUris)));
            combined = combined is null ? ofType : where.Push(FilterOperator.Or, Variant.FromStructure(combined), Variant.FromStructure(ofType));
        }

        return where;
    }

    /// <summary>
    /// Lists the event types of a profile, then those of each facet that the facet set holds.
    /// </summary>
    /// <param name="profile">Companion profile whose event types are requested.</param>
    /// <param name="facets">Facet set of the server.</param>
    /// <returns>The event types to request.</returns>
    // SDS-CMP-101 — Event types of a missing facet left out
    internal static IEnumerable<ExpandedNodeId> RequestedEventTypes(CompanionProfile profile, IReadOnlySet<string> facets)
    {
        foreach (var eventType in profile.EventTypes)
        {
            yield return eventType;
        }

        foreach (var facet in profile.Facets)
        {
            if (facets.Contains(facet.Uri))
            {
                foreach (var eventType in facet.EventTypes)
                {
                    yield return eventType;
                }
            }
        }
    }
}
