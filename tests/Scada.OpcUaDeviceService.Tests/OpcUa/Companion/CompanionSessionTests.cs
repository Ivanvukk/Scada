using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.EventStore;
using Scada.OpcUaDeviceService.Calling;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using Scada.OpcUaDeviceService.Tests.Fakes;
using EventRecord = Scada.EventStore.EventRecord;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Companion;

/// <summary>
/// The EUROMAP 77 part of a session over an address space model with one IMM interface whose Moulds container has a NodeVersion.
/// </summary>
public sealed class CompanionSessionTests
{
    private readonly NamespaceTable _namespaces = new();
    private readonly TypeTable _types;
    private readonly FakeViewServices _views = new();
    private readonly FakeAttributeServices _attributes = new();
    private readonly RecordingSubscription _subscription = new();
    private readonly ListLogger<CompanionSessionTests> _log = new();
    private readonly List<DiscoveryResult> _published = [];
    private readonly List<EventRecord> _events = [];
    private readonly List<AlarmRecord> _alarms = [];
    private readonly TaskCompletionSource _failed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly FakeNodeCache _nodeCache;
    private readonly NodeId _logbook;
    private readonly NodeId _machineLogbook;
    private readonly NodeId _messageCondition;
    private readonly NodeId _deviceSet;
    private readonly NodeId _imm;
    private readonly NodeId _moulds;
    private readonly NodeId _mouldsVersion;
    private readonly ushort _machine;
    private int _failures;
    private Func<EventRecord, ValueTask>? _publishEvent;
    private Func<AlarmRecord, ValueTask>? _publishAlarm;

    public CompanionSessionTests()
    {
        _namespaces.GetIndexOrAppend(DiIds.DiNamespace);
        _namespaces.GetIndexOrAppend(EuromapIds.GeneralTypesNamespace);
        _namespaces.GetIndexOrAppend(EuromapIds.Imm2MesNamespace);
        _machine = (ushort)_namespaces.GetIndexOrAppend("urn:test:machine");
        _types = new TypeTable(_namespaces);
        _types.AddSubtype(ObjectTypeIds.BaseObjectType, NodeId.Null);
        var immType = ExpandedNodeId.ToNodeId(EuromapIds.ImmMesInterfaceType, _namespaces);
        _types.AddSubtype(immType, ObjectTypeIds.BaseObjectType);
        _nodeCache = new FakeNodeCache(_types);
        _types.AddSubtype(ObjectTypeIds.BaseEventType, NodeId.Null);
        _types.AddSubtype(ObjectTypeIds.RefreshStartEventType, ObjectTypeIds.BaseEventType);
        _logbook = EventType(EuromapIds.LogbookEventType, ObjectTypeIds.BaseEventType, "LogbookEventType");
        _machineLogbook = EventType(new ExpandedNodeId("MachineLogbookEventType", "urn:test:machine"), _logbook, "MachineLogbookEventType");
        _messageCondition = EventType(EuromapIds.MessageConditionType, ObjectTypeIds.BaseEventType, "MessageConditionType");
        _deviceSet = ExpandedNodeId.ToNodeId(DiIds.DeviceSet, _namespaces);
        _imm = Add(_deviceSet, "IMM_1", new QualifiedName("IMM_1", _machine), immType);
        _moulds = Add(_imm, "IMM_1.Moulds", new QualifiedName(EuromapIds.Moulds.Name, (ushort)_namespaces.GetIndex(EuromapIds.Imm2MesNamespace)),
            ObjectTypeIds.BaseObjectType);
        _mouldsVersion = Add(_moulds, "IMM_1.Moulds.NodeVersion", InterfaceDiscovery.NodeVersion, VariableTypeIds.PropertyType);
        _requestJobList = EventType(EuromapIds.RequestJobListEventType, ObjectTypeIds.BaseEventType, "RequestJobListEventType");
        // Every facet of the profile, so the facet set leaves nothing out unless a test says so.
        ServerProfiles(EuromapIds.BasicFacet, EuromapIds.JobsFacet, EuromapIds.ProductionDatasetManagementFacet);
    }

    private readonly NodeId _requestJobList;

    private void ServerProfiles(params string[] profiles)
        => _attributes.Values[VariableIds.Server_ServerCapabilities_ServerProfileArray] = new DataValue(Variant.From((ArrayOf<string>)profiles));

    private static readonly IReadOnlyList<(string? NamespaceUri, string Name)> JobsPath = [EuromapIds.Jobs, (EuromapIds.Imm2MesNamespace, "ActiveJob")];

    private NodeId[] EventItemOfTypes()
    {
        var (_, options) = Assert.Single(_subscription.Added, a => a.Name == InterfaceEventItem);
        return Assert.IsType<EventFilter>(options.Filter).WhereClause.Elements.Span.ToArray()
            .Where(e => e.FilterOperator == FilterOperator.OfType)
            .Select(e => e.FilterOperands.Span[0].TryGetValue(out LiteralOperand? literal) && literal!.Value.TryGetValue(out NodeId id) ? id : NodeId.Null)
            .ToArray();
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.5")]
    [Trait("Requirement", "SDS-CMP-225")]
    public async Task Facet_set_of_the_first_discovery_is_held_by_the_session()
    {
        ServerProfiles(EuromapIds.BasicFacet, EuromapIds.JobsFacet);
        var session = NewSession();
        Assert.Null(session.Facets);

        await Start(session);

        Assert.Equal(new HashSet<string> { EuromapIds.BasicFacet, EuromapIds.JobsFacet }, session.Facets);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.3")]
    [Trait("Requirement", "FDS-CMP-10.4")]
    [Trait("Requirement", "SDS-CMP-101")]
    [Trait("Requirement", "SDS-CMP-102")]
    [Trait("Requirement", "SDS-CMP-225")]
    public async Task Event_types_of_a_missing_facet_are_not_subscribed_and_the_facet_is_logged_naming_the_device()
    {
        ServerProfiles(EuromapIds.BasicFacet, EuromapIds.ProductionDatasetManagementFacet);

        await Start(NewSession());

        var ofTypes = EventItemOfTypes();
        Assert.DoesNotContain(_requestJobList, ofTypes);
        Assert.Contains(ExpandedNodeId.ToNodeId(EuromapIds.RequestProductionDatasetReadEventType, _namespaces), ofTypes);
        var entry = Assert.Single(_log.Entries, e => e.Message.Contains(EuromapIds.JobsFacet, StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("IMM_1", entry.Message);
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains(EuromapIds.ProductionDatasetManagementFacet, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.3")]
    [Trait("Requirement", "FDS-EMAP-05.12")]
    [Trait("Requirement", "SDS-CMP-101")]
    [Trait("Requirement", "SDS-CMP-177")]
    public async Task Event_of_a_listed_facet_event_type_is_queued()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_requestJobList));

        Assert.Equal("RequestJobListEventType", Assert.Single(_events).EventTypeName);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.3")]
    [Trait("Requirement", "SDS-CMP-101")]
    [Trait("Requirement", "SDS-CMP-177")]
    public async Task Event_of_a_missing_facet_event_type_is_ignored()
    {
        ServerProfiles(EuromapIds.BasicFacet);
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_requestJobList));

        Assert.Empty(_events);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.6")]
    [Trait("Requirement", "SDS-CMP-254")]
    public void Facet_method_before_any_completed_discovery_needs_a_missing_facet()
    {
        var session = NewSession();

        Assert.Equal(EuromapIds.JobsFacet, session.MissingFacet(JobsPath)?.Uri);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.1")]
    [Trait("Requirement", "FDS-CMP-10.5")]
    [Trait("Requirement", "SDS-CMP-226")]
    public async Task Missing_facet_is_the_one_owning_the_first_object_that_the_server_does_not_list()
    {
        ServerProfiles(EuromapIds.BasicFacet, EuromapIds.ProductionDatasetManagementFacet);
        var session = NewSession();
        await Start(session);

        Assert.Equal(EuromapIds.JobsFacet, session.MissingFacet(JobsPath)?.Uri);
        Assert.Null(session.MissingFacet([EuromapIds.ProductionDatasetManagement]));
        Assert.Null(session.MissingFacet([EuromapIds.MachineInformation]));
        Assert.Null(session.MissingFacet([]));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.5")]
    [Trait("Requirement", "SDS-CMP-226")]
    public async Task Plain_name_request_to_a_missing_facet_object_is_rejected_FacetMissing()
    {
        ServerProfiles(EuromapIds.BasicFacet, EuromapIds.ProductionDatasetManagementFacet);
        var session = NewSession();
        await Start(session);
        var server = new FakeMethodSession();
        var request = new MethodCallRequest("IMM_1", "Jobs", "StartJob", [], DateTime.UtcNow);

        var reply = await MethodCallHandler.CallAsync(server.Views, server.Attributes, server, server.NamespaceUris, server.Converter, request,
            session.MissingFacet, CancellationToken.None);

        Assert.Equal(EuromapIds.JobsFacet, session.MissingFacet([(null, EuromapIds.Jobs.Name)])?.Uri);
        Assert.Equal(MethodCallResult.Rejected, reply.Result);
        Assert.Equal(MethodCallRejectReason.FacetMissing, reply.Reason);
        Assert.Empty(server.Calls);
    }

    private string EventItem => "companion/ModelChange/" + _imm;

    private string NodeVersionItem => "companion/NodeVersion/" + _mouldsVersion;

    private string InterfaceEventItem => "companion/Events/" + _imm;

    /// <summary>Names of the added model change and NodeVersion items, without the event items of phase 2.</summary>
    private IEnumerable<string> WatchItems => _subscription.Added.Select(a => a.Name).Where(n => !n.StartsWith("companion/Events/", StringComparison.Ordinal));

    private int Discoveries => _views.Browsed.Count(b => b.NodeId == _deviceSet);

    private static readonly Guid DeviceId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private static readonly byte[] AdrEventId = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    private static readonly DateTime AdrTime = new(2026, 12, 21, 9, 30, 0, 125, DateTimeKind.Utc);

    private NodeId EventType(ExpandedNodeId id, NodeId superType, string name)
    {
        var nodeId = ExpandedNodeId.ToNodeId(id, _namespaces);
        _types.AddSubtype(nodeId, superType);
        _nodeCache.Names[nodeId] = new QualifiedName(name, nodeId.NamespaceIndex);
        return nodeId;
    }

    /// <summary>Event fields in the order of the event filter, with the values of the ADR example.</summary>
    private static ArrayOf<Variant> Fields(NodeId eventType, NodeId? condition = null, bool withSeverity = true, bool? activeState = null,
        bool? retain = null) => new[]
    {
        Variant.From(ByteString.From(AdrEventId)),
        Variant.From(eventType),
        Variant.From((DateTimeUtc)AdrTime),
        withSeverity ? Variant.From((ushort)500) : default,
        Variant.From(new LocalizedText("Mould changed")),
        Variant.From("IMM_Acme_12345"),
        condition is null ? default : Variant.From(condition.Value),
        activeState is null ? default : Variant.From(activeState.Value),
        retain is null ? default : Variant.From(retain.Value)
    };

    private ValueTask PublishAlarm(AlarmRecord record, CancellationToken cancellationToken)
    {
        if (_publishAlarm is not null)
        {
            return _publishAlarm(record);
        }

        lock (_alarms)
        {
            _alarms.Add(record);
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask PublishEvent(EventRecord record, CancellationToken cancellationToken)
    {
        if (_publishEvent is not null)
        {
            return _publishEvent(record);
        }

        lock (_events)
        {
            _events.Add(record);
        }

        return ValueTask.CompletedTask;
    }

    private void OnFailed()
    {
        Interlocked.Increment(ref _failures);
        _failed.TrySetResult();
    }

    private NodeId Add(NodeId parent, string id, QualifiedName browseName, NodeId typeDefinition)
    {
        var node = new NodeId(id, _machine);
        if (!_views.ChildrenOf.TryGetValue(parent, out var children))
        {
            _views.ChildrenOf[parent] = children = [];
        }

        children.Add(new ReferenceDescription { NodeId = node, BrowseName = browseName, TypeDefinition = typeDefinition });
        _views.ChildrenOf.TryAdd(node, []);
        return node;
    }

    private InterfaceDiscovery Discovery() => new(Euromap77Profile.Instance, _views, _attributes, new FakeAsyncTypeTable(_types), _types, _namespaces, _log, "IMM_1");

    private CompanionSession NewSession(Func<DiscoveryResult, ValueTask>? publish = null, bool reconnectOnFailedDiscovery = true)
        => new(Euromap77Profile.Instance, Discovery(), (result, _) => publish?.Invoke(result) ?? Record(result), PublishEvent, PublishAlarm,
            _nodeCache.Cache,
            _namespaces, _log, DeviceId, "IMM_1", OnFailed, reconnectOnFailedDiscovery);

    private Task Start(CompanionSession session) => session.StartDiscovery(_subscription.Subscription);

    private ValueTask Record(DiscoveryResult result)
    {
        _published.Add(result);
        return ValueTask.CompletedTask;
    }

    /// <summary>Breaks the browse of the DeviceSet, so the next discovery fails.</summary>
    private void FailDiscovery() => _views.ChildrenOf[_deviceSet] = null!;

    private static ArrayOf<Variant> ModelChange(NodeId affected)
    {
        var change = new ModelChangeStructureDataType { Affected = affected, Verb = 1 };
        return new[] { Variant.From((ArrayOf<ExtensionObject>)new[] { new ExtensionObject(change, false) }) };
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.1")]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-28")]
    [Trait("Requirement", "SDS-CMP-41")]
    public async Task One_discovery_runs_on_the_session_and_its_completed_result_is_published_once()
    {
        await Start(NewSession());

        var result = Assert.Single(_published);
        Assert.Equal("IMM_1", Assert.Single(result.Interfaces).Name);
        Assert.Equal(1, Discoveries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.1")]
    [Trait("Requirement", "SDS-CMP-06")]
    [Trait("Requirement", "SDS-CMP-28")]
    public async Task Discovery_of_an_ended_session_is_cancelled_publishes_nothing_and_logs_nothing()
    {
        var session = NewSession();
        session.End();

        await Start(session);

        Assert.Empty(_published);
        Assert.Empty(_attributes.Reads);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-41")]
    [Trait("Requirement", "SDS-OPC-141")]
    public async Task Failed_publish_is_logged_at_error_and_never_faults_the_session()
    {
        await Start(NewSession(_ => throw new InvalidOperationException("broker channel closed")));

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.11")]
    [Trait("Requirement", "SDS-CMP-40")]
    public async Task Refused_model_change_and_node_version_items_are_each_logged_at_error_naming_the_device()
    {
        _subscription.Refuse = true;

        await Start(NewSession());

        // The refused event item of phase 2 logs its own Error (SDS-CMP-127).
        Assert.Equal(2, _log.Entries.Count(e => e.Level == LogLevel.Error && e.Message.Contains("model changes", StringComparison.Ordinal)));
        Assert.All(_log.Entries, e => Assert.Contains("IMM_1", e.Message));
        Assert.Single(_published);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-113")]
    public async Task Model_change_and_node_version_items_are_named_with_the_companion_prefix()
    {
        await Start(NewSession());

        Assert.Equal(["companion/ModelChange/" + _imm, "companion/NodeVersion/" + _mouldsVersion], WatchItems);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.11")]
    [Trait("Requirement", "SDS-CMP-40")]
    public async Task Server_rejected_model_change_and_node_version_items_are_reported_once_and_tag_items_never()
    {
        var session = NewSession();
        await Start(session);
        _subscription.Reject(EventItem, StatusCodes.BadNodeIdUnknown);
        _subscription.Reject(NodeVersionItem, StatusCodes.BadNodeIdUnknown);

        Assert.True(session.TryForgetRejectedWatch(EventItem));
        Assert.True(session.TryForgetRejectedWatch(NodeVersionItem));
        Assert.False(session.TryForgetRejectedWatch(EventItem));
        Assert.False(session.TryForgetRejectedWatch(NodeVersionItem));
        Assert.False(session.TryForgetRejectedWatch(Guid.NewGuid().ToString()));
        Assert.Empty(_log.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-42")]
    public async Task Failed_discovery_is_logged_at_error_and_publishes_nothing()
    {
        FailDiscovery();

        await Start(NewSession());

        Assert.Empty(_published);
        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("Discovery of the companion interfaces failed", entry.Message);
        Assert.Contains("IMM_1", entry.Message);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-36")]
    [Trait("Requirement", "SDS-CMP-37")]
    public async Task First_discovery_adds_a_model_change_event_item_on_the_IMM_interface_and_a_value_item_per_container_NodeVersion()
    {
        await Start(NewSession());

        Assert.Equal([EventItem, NodeVersionItem], WatchItems);
        var eventOptions = _subscription.Added[0].Options;
        Assert.Equal(_imm, eventOptions.StartNodeId);
        Assert.Equal(Attributes.EventNotifier, eventOptions.AttributeId);
        var filter = Assert.IsType<EventFilter>(eventOptions.Filter);
        var select = Assert.Single(filter.SelectClauses.Span.ToArray());
        Assert.Equal(ObjectTypeIds.GeneralModelChangeEventType, select.TypeDefinitionId);
        Assert.Equal(new QualifiedName(BrowseNames.Changes), Assert.Single(select.BrowsePath.Span.ToArray()));
        Assert.Equal(FilterOperator.OfType, Assert.Single(filter.WhereClause.Elements.Span.ToArray()).FilterOperator);
        var versionOptions = _subscription.Added[1].Options;
        Assert.Equal(_mouldsVersion, versionOptions.StartNodeId);
        Assert.Equal(Attributes.Value, versionOptions.AttributeId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "SDS-CMP-36")]
    public async Task Model_change_naming_a_container_or_its_child_repeats_the_discovery_and_publishes_again()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(EventItem, ModelChange(_moulds));
        await session.OnEvent(EventItem, ModelChange(_mouldsVersion));

        Assert.Equal(3, Discoveries);
        Assert.Equal(3, _published.Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "SDS-CMP-36")]
    public async Task Model_change_naming_a_node_outside_the_containers_or_from_another_item_does_not_repeat_the_discovery()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(EventItem, ModelChange(_imm));
        await session.OnEvent("other", ModelChange(_moulds));
        await session.OnEvent(EventItem, []);

        Assert.Equal(1, Discoveries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "SDS-CMP-36")]
    public async Task Model_change_naming_a_container_child_found_by_a_repeated_discovery_repeats_it_again()
    {
        var session = NewSession();
        await Start(session);
        var mould = Add(_moulds, "IMM_1.Moulds.Mould_1", new QualifiedName("Mould_1", _machine), ObjectTypeIds.BaseObjectType);
        await session.OnEvent(EventItem, ModelChange(_moulds));

        await session.OnEvent(EventItem, ModelChange(mould));

        Assert.Equal(3, Discoveries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-37")]
    public async Task NodeVersion_change_after_the_first_notification_repeats_the_discovery()
    {
        var session = NewSession();
        await Start(session);

        await session.OnDataChange(NodeVersionItem);
        Assert.Equal(1, Discoveries);

        await session.OnDataChange(NodeVersionItem);
        await session.OnDataChange(NodeVersionItem);
        Assert.Equal(3, Discoveries);
        Assert.Equal(3, _published.Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-37")]
    public async Task Value_of_an_unknown_item_does_not_repeat_the_discovery()
    {
        var session = NewSession();
        await Start(session);

        await session.OnDataChange("other");
        await session.OnDataChange("other");
        await session.OnDataChange(null);

        Assert.Equal(1, Discoveries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-42")]
    public async Task Failed_repeated_discovery_is_logged_at_error_and_publishes_nothing()
    {
        var session = NewSession();
        await Start(session);
        FailDiscovery();

        await session.OnEvent(EventItem, ModelChange(_moulds));

        Assert.Single(_published);
        Assert.Equal(LogLevel.Error, Assert.Single(_log.Entries).Level);
        Assert.Equal(0, Volatile.Read(ref _failures));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.20")]
    [Trait("Requirement", "SDS-CMP-42")]
    [Trait("Requirement", "SDS-CMP-174")]
    [Trait("Requirement", "SDS-CMP-176")]
    public async Task Failed_first_discovery_is_logged_at_error_and_fails_the_connection_once()
    {
        FailDiscovery();
        var session = NewSession(reconnectOnFailedDiscovery: true);

        await Start(session);
        await Start(session);

        Assert.Empty(_published);
        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("Discovery of the companion interfaces failed", entry.Message);
        Assert.Equal(1, Volatile.Read(ref _failures));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.21")]
    [Trait("Requirement", "SDS-CMP-42")]
    [Trait("Requirement", "SDS-CMP-175")]
    [Trait("Requirement", "SDS-CMP-176")]
    public async Task Failed_first_discovery_with_reconnect_off_is_logged_at_error_and_keeps_the_session()
    {
        FailDiscovery();
        var session = NewSession(reconnectOnFailedDiscovery: false);

        await Start(session);

        Assert.Empty(_published);
        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("Discovery of the companion interfaces failed", entry.Message);
        Assert.Equal(0, Volatile.Read(ref _failures));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-114")]
    [Trait("Requirement", "SDS-CMP-115")]
    public async Task Repeated_discoveries_of_one_IMM_interface_run_one_after_the_other()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstRepeatPublishing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var discoveriesWhenReleased = 0;
        var session = NewSession(async result =>
        {
            _published.Add(result);
            if (_published.Count == 2)
            {
                firstRepeatPublishing.SetResult();
                await release.Task;
                // The first repeat still holds the semaphore here, so the second one has not browsed yet.
                discoveriesWhenReleased = Discoveries;
            }
        });
        await Start(session);
        // The first NodeVersion notification only reports the current value.
        await session.OnDataChange(NodeVersionItem);

        var first = session.OnEvent(EventItem, ModelChange(_moulds));
        await firstRepeatPublishing.Task;
        var second = session.OnDataChange(NodeVersionItem);

        release.SetResult();
        await first;
        await second;
        Assert.Equal(2, discoveriesWhenReleased);
        Assert.Equal(3, Discoveries);
        Assert.Equal(3, _published.Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-114")]
    [Trait("Requirement", "SDS-CMP-115")]
    public async Task Model_changes_on_two_interfaces_during_a_discovery_run_exactly_one_more_discovery_never_two_at_once()
    {
        var imm2 = Add(_deviceSet, "IMM_2", new QualifiedName("IMM_2", _machine), ExpandedNodeId.ToNodeId(EuromapIds.ImmMesInterfaceType, _namespaces));
        var moulds2 = Add(imm2, "IMM_2.Moulds",
            new QualifiedName(EuromapIds.Moulds.Name, (ushort)_namespaces.GetIndex(EuromapIds.Imm2MesNamespace)), ObjectTypeIds.BaseObjectType);
        var session = NewSession();
        await Start(session);
        Assert.Equal(2, _subscription.Added.Count(a => a.Name.StartsWith("companion/ModelChange/", StringComparison.Ordinal)));
        var running = 0;
        var mostAtOnce = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _views.BeforeBrowse = async _ =>
        {
            mostAtOnce = Math.Max(mostAtOnce, Interlocked.Increment(ref running));
            entered.TrySetResult();
            await release.Task;
            Interlocked.Decrement(ref running);
        };

        var repeat = session.OnEvent(EventItem, ModelChange(_moulds));
        await entered.Task;
        await session.OnEvent("companion/ModelChange/" + imm2, ModelChange(moulds2));
        await session.OnEvent(EventItem, ModelChange(_moulds));
        release.SetResult();
        await repeat;

        Assert.Equal(3, Discoveries);
        Assert.Equal(3, _published.Count);
        Assert.Equal(1, mostAtOnce);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.12")]
    [Trait("Requirement", "SDS-CMP-116")]
    public async Task Session_ending_during_a_discovery_is_logged_at_information_not_as_a_failure()
    {
        var session = NewSession();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _views.BeforeBrowse = async ct =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        };

        var discovery = Start(session);
        await entered.Task;
        session.End();
        await discovery;

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("IMM_1", entry.Message);
        Assert.Empty(_published);
        Assert.Equal(0, Volatile.Read(ref _failures));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.12")]
    [Trait("Requirement", "SDS-CMP-116")]
    public async Task Discovery_failing_after_the_session_ended_is_logged_at_information()
    {
        var session = NewSession();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _views.BeforeBrowse = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
            throw new ServiceResultException(StatusCodes.BadSessionClosed);
        };

        var discovery = Start(session);
        await entered.Task;
        session.End();
        release.SetResult();
        await discovery;

        Assert.Equal(LogLevel.Information, Assert.Single(_log.Entries).Level);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-42")]
    public async Task Discovery_failing_while_the_session_is_open_is_logged_at_error()
    {
        _views.BrowseFailure = new ServiceResultException(StatusCodes.BadSessionClosed);

        await Start(NewSession());

        Assert.Equal(LogLevel.Error, Assert.Single(_log.Entries).Level);
        Assert.Empty(_published);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "SDS-CMP-119")]
    public async Task End_called_twice_or_during_a_discovery_throws_nothing()
    {
        // The session's token reaches each Browse, and its WaitHandle throws once the source is disposed.
        var idleToken = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        _views.BeforeBrowse = token =>
        {
            idleToken.TrySetResult(token);
            return Task.CompletedTask;
        };
        var idle = NewSession();
        await Start(idle);
        var idleSessionEnd = await idleToken.Task;
        Assert.NotNull(idleSessionEnd.WaitHandle);
        idle.End();
        idle.End();
        Assert.Throws<ObjectDisposedException>(() => idleSessionEnd.WaitHandle);

        var busy = NewSession();
        var entered = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _views.BeforeBrowse = async token =>
        {
            entered.TrySetResult(token);
            await release.Task;
        };
        var discovery = Start(busy);
        var busySessionEnd = await entered.Task;
        busy.End();
        busy.End();
        // The running discovery holds the gate, so End cancels without disposing.
        Assert.True(busySessionEnd.IsCancellationRequested);
        Assert.NotNull(busySessionEnd.WaitHandle);
        release.SetResult();
        await discovery;
        // The discovery that held the gate disposed the resources when it ended.
        Assert.Throws<ObjectDisposedException>(() => busySessionEnd.WaitHandle);
        var discoveries = Discoveries;
        await busy.OnDataChange(NodeVersionItem);
        await busy.OnEvent(EventItem, ModelChange(_moulds));
        await Start(busy);

        Assert.Equal(discoveries, Discoveries);
        Assert.DoesNotContain(_log.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-11.3")]
    [Trait("Requirement", "SDS-CMP-04")]
    [Trait("Requirement", "SDS-CMP-118")]
    public void Session_holds_the_companion_profile_it_was_created_with()
    {
        Assert.Same(Euromap77Profile.Instance, NewSession().Profile);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-06")]
    [Trait("Requirement", "SDS-CMP-37")]
    public async Task Changes_after_the_session_ended_repeat_nothing()
    {
        var session = NewSession();
        await Start(session);
        await session.OnDataChange(NodeVersionItem);
        session.End();

        await session.OnDataChange(NodeVersionItem);
        await session.OnEvent(EventItem, ModelChange(_moulds));

        Assert.Equal(1, Discoveries);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.1")]
    [Trait("Requirement", "FDS-CMP-05.5")]
    [Trait("Requirement", "SDS-CMP-58")]
    [Trait("Requirement", "SDS-CMP-67")]
    [Trait("Requirement", "SDS-CMP-130")]
    public async Task First_discovery_adds_one_event_item_per_Interface_on_its_EventNotifier_with_the_profile_event_filter()
    {
        await Start(NewSession());

        var (name, options) = Assert.Single(_subscription.Added, a => a.Name.StartsWith("companion/Events/", StringComparison.Ordinal));
        Assert.Equal(InterfaceEventItem, name);
        Assert.Equal(_imm, options.StartNodeId);
        Assert.Equal(Attributes.EventNotifier, options.AttributeId);
        var filter = Assert.IsType<EventFilter>(options.Filter);
        Assert.Equal(9, filter.SelectClauses.Count);
        Assert.Equal(FilterOperator.Or, filter.WhereClause.Elements.Span[0].FilterOperator);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.5")]
    [Trait("Requirement", "SDS-CMP-67")]
    public async Task Each_new_session_adds_its_own_event_items_on_its_own_subscription()
    {
        await Start(NewSession());
        var next = new RecordingSubscription();

        await NewSession().StartDiscovery(next.Subscription);

        Assert.Contains(InterfaceEventItem, next.Names);
        Assert.Single(_subscription.Added, a => a.Name == InterfaceEventItem);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.1")]
    [Trait("Requirement", "SDS-CMP-69")]
    [Trait("Requirement", "SDS-CMP-136")]
    public async Task Condition_refresh_is_called_once_only_after_the_event_items_are_created()
    {
        _subscription.CreateOnAdd = false;
        var session = NewSession();
        await Start(session);
        session.CheckEventItems();
        Assert.Equal(0, _subscription.ConditionRefreshes);

        _subscription.Create(InterfaceEventItem);
        session.CheckEventItems();
        await _subscription.ConditionRefreshCalled.WaitAsync(TimeSpan.FromSeconds(10));
        session.CheckEventItems();

        Assert.Equal(1, _subscription.ConditionRefreshes);
        Assert.Equal(0, Volatile.Read(ref _failures));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.24")]
    [Trait("Requirement", "SDS-CMP-127")]
    [Trait("Requirement", "SDS-CMP-259")]
    public async Task Event_item_the_server_did_not_create_logs_one_error_with_its_status_and_the_session_stays_without_refresh()
    {
        _subscription.CreateOnAdd = false;
        var session = NewSession();
        await Start(session);

        _subscription.Reject(InterfaceEventItem, StatusCodes.BadMonitoredItemFilterUnsupported);
        session.CheckEventItems();
        session.CheckEventItems();

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("IMM_1", entry.Message);
        Assert.Contains(nameof(StatusCodes.BadMonitoredItemFilterUnsupported), entry.Message);
        Assert.Equal(0, Volatile.Read(ref _failures));
        Assert.Equal(0, _subscription.ConditionRefreshes);
        Assert.Empty(_subscription.Removed);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.24")]
    [Trait("Requirement", "FDS-CMP-06.1")]
    [Trait("Requirement", "SDS-CMP-69")]
    [Trait("Requirement", "SDS-CMP-127")]
    [Trait("Requirement", "SDS-CMP-259")]
    public async Task Condition_refresh_runs_for_the_other_event_items_when_one_is_rejected()
    {
        var imm2 = Add(_deviceSet, "IMM_2", new QualifiedName("IMM_2", _machine), ExpandedNodeId.ToNodeId(EuromapIds.ImmMesInterfaceType, _namespaces));
        _subscription.CreateOnAdd = false;
        var session = NewSession();
        await Start(session);

        _subscription.Reject(InterfaceEventItem, StatusCodes.BadMonitoredItemFilterUnsupported);
        _subscription.Create("companion/Events/" + imm2);
        session.CheckEventItems();
        await _subscription.ConditionRefreshCalled.WaitAsync(TimeSpan.FromSeconds(10));
        await session.OnEvent("companion/Events/" + imm2, Fields(_logbook));

        Assert.Equal(LogLevel.Error, Assert.Single(_log.Entries).Level);
        Assert.Equal(1, _subscription.ConditionRefreshes);
        Assert.Equal(0, Volatile.Read(ref _failures));
        Assert.Single(_events);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.24")]
    [Trait("Requirement", "SDS-CMP-127")]
    [Trait("Requirement", "SDS-CMP-138")]
    [Trait("Requirement", "SDS-CMP-259")]
    public async Task Event_item_the_client_refused_logs_one_error_with_status_Bad_and_the_session_stays_without_refresh()
    {
        _subscription.Refuse = true;

        await Start(NewSession());

        var entry = Assert.Single(_log.Entries, e => e.Message.Contains("cannot monitor the events", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("interface IMM_1", entry.Message);
        Assert.EndsWith("status Bad [0x80000000]", entry.Message);
        Assert.Equal(0, Volatile.Read(ref _failures));
        Assert.Equal(0, _subscription.ConditionRefreshes);
    }

    public static TheoryData<string> NotSupportedRefreshStatuses =>
        [nameof(StatusCodes.BadNotSupported), nameof(StatusCodes.BadNotImplemented), nameof(StatusCodes.BadMethodInvalid),
            nameof(StatusCodes.BadNodeIdUnknown)];

    private static StatusCode StatusCodeNamed(string name) => (StatusCode)typeof(StatusCodes).GetField(name)!.GetValue(null)!;

    [Theory]
    [MemberData(nameof(NotSupportedRefreshStatuses))]
    [Trait("Requirement", "FDS-CMP-06.4")]
    [Trait("Requirement", "SDS-CMP-132")]
    public async Task Condition_refresh_the_server_does_not_support_logs_a_warning_and_the_session_continues(string status)
    {
        // The SDK reports a Bad result of the ConditionRefresh call as this exception.
        _subscription.ConditionRefresh = _ => throw new ServiceResultException(StatusCodeNamed(status));
        var session = NewSession();

        await Start(session);
        await _log.NextAsync(LogLevel.Warning);
        await session.OnEvent(InterfaceEventItem, Fields(_logbook));

        var entry = Assert.Single(_log.Entries);
        Assert.Contains("IMM_1", entry.Message);
        Assert.Contains(status, entry.Message);
        Assert.Equal(0, Volatile.Read(ref _failures));
        Assert.Single(_events);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.5")]
    [Trait("Requirement", "SDS-CMP-133")]
    [Trait("Requirement", "SDS-CMP-131")]
    [Trait("Requirement", "SDS-CMP-137")]
    public async Task Failed_condition_refresh_with_another_status_logs_an_error_with_its_status_and_ends_the_connection()
    {
        _subscription.ConditionRefresh = _ => throw new ServiceResultException(StatusCodes.BadInternalError);

        await Start(NewSession());
        await _failed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("IMM_1", entry.Message);
        Assert.Contains(nameof(StatusCodes.BadInternalError), entry.Message);
        Assert.Equal(1, _failures);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.5")]
    [Trait("Requirement", "SDS-CMP-133")]
    [Trait("Requirement", "SDS-CMP-131")]
    public async Task Condition_refresh_that_throws_another_exception_logs_an_error_and_ends_the_connection()
    {
        _subscription.ConditionRefresh = _ => throw new InvalidOperationException("refresh broke");

        await Start(NewSession());
        await _failed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<InvalidOperationException>(entry.Exception);
        Assert.Equal(1, _failures);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.14")]
    [Trait("Requirement", "SDS-CMP-180")]
    public async Task Events_are_queued_in_arrival_order_when_the_first_takes_longer_to_map()
    {
        var firstMapped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _nodeCache.FirstGetNodeDelay = firstMapped.Task;
        var session = NewSession();
        await Start(session);

        var first = session.OnEvent(InterfaceEventItem, Fields(_logbook));
        var second = session.OnEvent(InterfaceEventItem, Fields(_machineLogbook));
        Assert.False(second.IsCompleted);
        firstMapped.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["LogbookEventType", "MachineLogbookEventType"], _events.Select(e => e.EventTypeName));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.14")]
    [Trait("Requirement", "SDS-CMP-180")]
    public async Task End_completes_the_event_reader_and_later_events_are_not_queued()
    {
        var session = NewSession();
        await Start(session);

        session.End();
        await session.EventReader.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(session.OnEvent(InterfaceEventItem, Fields(_logbook)).IsCompletedSuccessfully);
        Assert.Empty(_events);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.12")]
    [Trait("Requirement", "FDS-CMP-05.13")]
    [Trait("Requirement", "SDS-CMP-177")]
    [Trait("Requirement", "SDS-CMP-178")]
    [Trait("Requirement", "SDS-CMP-179")]
    [Trait("Requirement", "SDS-CMP-135")]
    public async Task Event_of_a_subtype_of_a_profile_event_type_is_queued_as_one_device_event_record()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_machineLogbook));

        var message = Assert.Single(_events);
        Assert.Equal(DeviceId, message.DeviceId);
        Assert.Equal(EventKind.Device, message.Kind);
        Assert.Equal("MachineLogbookEventType", message.EventTypeName);
        Assert.Equal("nsu=urn:test:machine;s=MachineLogbookEventType", message.EventType);
        Assert.Null(message.ConditionId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.20")]
    [Trait("Requirement", "SDS-CMP-216")]
    public void Event_record_without_a_condition_is_not_an_alarm_change()
    {
        var record = CompanionSession.CreateEventRecord(DeviceId, Fields(_logbook), "LogbookEventType", _namespaces);

        Assert.Null(record.ConditionId);
        Assert.False(record.IsAlarm);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.15")]
    [Trait("Requirement", "SDS-CMP-215")]
    public void Event_record_of_a_condition_is_an_alarm_change()
    {
        var record = CompanionSession.CreateEventRecord(DeviceId, Fields(_messageCondition, new NodeId("IMM_1.Message_1", _machine), activeState: true),
            "MessageConditionType", _namespaces);

        Assert.NotNull(record.ConditionId);
        Assert.True(record.IsAlarm);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.6")]
    [Trait("Requirement", "FDS-CMP-05.13")]
    [Trait("Requirement", "SDS-CMP-62")]
    [Trait("Requirement", "SDS-CMP-177")]
    [Trait("Requirement", "SDS-CMP-179")]
    [Trait("Requirement", "SDS-CMP-135")]
    public async Task Condition_is_queued_with_the_NodeId_of_its_condition_instance()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_messageCondition, new NodeId("IMM_1.Message_1", _machine), activeState: true));

        var message = Assert.Single(_events);
        Assert.Equal("MessageConditionType", message.EventTypeName);
        Assert.Equal("nsu=urn:test:machine;s=IMM_1.Message_1", message.ConditionId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.12")]
    [Trait("Requirement", "SDS-CMP-177")]
    public async Task Events_of_other_types_such_as_RefreshStartEventType_are_ignored()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(ObjectTypeIds.RefreshStartEventType));

        Assert.Empty(_events);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.9")]
    [Trait("Requirement", "SDS-CMP-129")]
    public async Task Event_that_cannot_be_mapped_is_logged_at_error_and_dropped_without_throwing()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_logbook, withSeverity: false));
        await session.OnEvent(InterfaceEventItem, Fields(_logbook));

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("IMM_1", entry.Message);
        Assert.Single(_events);
        Assert.Equal(0, _failures);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.9")]
    [Trait("Requirement", "SDS-CMP-129")]
    public async Task Event_whose_queueing_fails_is_logged_at_error_and_dropped_without_throwing()
    {
        _publishEvent = _ => throw new InvalidOperationException("event queue failed");
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_logbook));

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.7")]
    [Trait("Requirement", "FDS-CMP-06.8")]
    [Trait("Requirement", "SDS-CMP-195")]
    [Trait("Requirement", "SDS-CMP-196")]
    [Trait("Requirement", "SDS-CMP-197")]
    [Trait("Requirement", "SDS-CMP-201")]
    public async Task Condition_is_queued_as_one_alarm_record_with_the_event_properties_and_Active_from_ActiveState_Id()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_messageCondition, new NodeId("IMM_1.Message_1", _machine), activeState: false, retain: true));

        var eventRecord = Assert.Single(_events);
        var alarm = Assert.Single(_alarms);
        Assert.Equal(new AlarmRecord(eventRecord.DeviceId, eventRecord.Kind, eventRecord.EventId, eventRecord.EventType, eventRecord.EventTypeName,
            eventRecord.DeviceTime, eventRecord.Severity, eventRecord.Message, eventRecord.SourceName, "nsu=urn:test:machine;s=IMM_1.Message_1",
            false), alarm);
        Assert.Equal(EventKind.Device, alarm.Kind);
        Assert.Equal(TimeSpan.Zero, alarm.DeviceTime.Offset);
        Assert.Equal(AdrTime.Ticks, alarm.DeviceTime.UtcTicks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Requirement", "FDS-CMP-06.8")]
    [Trait("Requirement", "SDS-CMP-197")]
    public async Task Condition_without_a_Boolean_ActiveState_Id_takes_Active_from_Retain(bool retain)
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_messageCondition, new NodeId("IMM_1.Message_1", _machine), retain: retain));

        Assert.Equal(retain, Assert.Single(_alarms).Active);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.8")]
    [Trait("Requirement", "FDS-CMP-06.14")]
    [Trait("Requirement", "SDS-CMP-198")]
    [Trait("Requirement", "SDS-CMP-200")]
    [Trait("Requirement", "SDS-CMP-129")]
    public async Task Condition_without_a_readable_active_state_is_logged_with_no_alarm_record_and_its_event_record_still_queued()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_messageCondition, new NodeId("IMM_1.Message_1", _machine)));

        Assert.Single(_events);
        Assert.Empty(_alarms);
        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("IMM_1", entry.Message);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.14")]
    [Trait("Requirement", "SDS-CMP-200")]
    public async Task Failing_alarm_queueing_leaves_the_event_record_of_the_condition_queued()
    {
        _publishAlarm = _ => throw new InvalidOperationException("alarm queue failed");
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_messageCondition, new NodeId("IMM_1.Message_1", _machine), activeState: true));

        Assert.Single(_events);
        Assert.Equal(LogLevel.Error, Assert.Single(_log.Entries).Level);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-06.7")]
    [Trait("Requirement", "SDS-CMP-195")]
    public async Task Event_without_a_condition_gives_no_alarm_record()
    {
        var session = NewSession();
        await Start(session);

        await session.OnEvent(InterfaceEventItem, Fields(_logbook, activeState: true));

        Assert.Single(_events);
        Assert.Empty(_alarms);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-05.13")]
    [Trait("Requirement", "SDS-CMP-178")]
    [Trait("Requirement", "SDS-CMP-179")]
    [Trait("Requirement", "FDS-CMP-05.20")]
    [Trait("Requirement", "SDS-CMP-216")]
    public void Event_record_holds_every_field_with_the_device_time_in_UTC()
    {
        var record = CompanionSession.CreateEventRecord(DeviceId, Fields(_logbook), "LogbookEventType", _namespaces);

        Assert.Equal(new EventRecord(DeviceId, EventKind.Device, "AAECAwQFBgcICQoLDA0ODw==",
            "nsu=http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/;i=1011", "LogbookEventType", new DateTimeOffset(AdrTime), 500,
            "Mould changed", "IMM_Acme_12345", null, false), record);
        Assert.Equal(TimeSpan.Zero, record.DeviceTime.Offset);
        Assert.Equal(AdrTime.Ticks, record.DeviceTime.UtcTicks);
    }

    [Fact]
    [Trait("Requirement", "SDS-CMP-172")]
    public async Task A_second_start_of_the_discovery_does_nothing_and_the_items_are_added_once()
    {
        var session = NewSession();

        await Start(session);
        await Start(session);

        Assert.Single(_published);
        Assert.Equal(1, Discoveries);
        Assert.Equal([EventItem, NodeVersionItem], WatchItems);
        Assert.Single(_subscription.Added, a => a.Name == InterfaceEventItem);
    }
}
