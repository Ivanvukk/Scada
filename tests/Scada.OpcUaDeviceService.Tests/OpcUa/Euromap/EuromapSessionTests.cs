using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Euromap;

/// <summary>
/// The EUROMAP 77 part of a session over an address space model with one IMM interface whose Moulds container has a NodeVersion.
/// </summary>
public sealed class EuromapSessionTests
{
    private readonly NamespaceTable _namespaces = new();
    private readonly TypeTable _types;
    private readonly FakeViewServices _views = new();
    private readonly FakeAttributeServices _attributes = new();
    private readonly RecordingSubscription _subscription = new();
    private readonly ListLogger<EuromapSessionTests> _log = new();
    private readonly List<ImmDiscoveryResult> _published = [];
    private readonly NodeId _deviceSet;
    private readonly NodeId _imm;
    private readonly NodeId _moulds;
    private readonly NodeId _mouldsVersion;
    private readonly ushort _machine;

    public EuromapSessionTests()
    {
        _namespaces.GetIndexOrAppend(EuromapIds.DiNamespace);
        _namespaces.GetIndexOrAppend(EuromapIds.GeneralTypesNamespace);
        _namespaces.GetIndexOrAppend(EuromapIds.Imm2MesNamespace);
        _machine = (ushort)_namespaces.GetIndexOrAppend("urn:test:machine");
        _types = new TypeTable(_namespaces);
        _types.AddSubtype(ObjectTypeIds.BaseObjectType, NodeId.Null);
        var immType = ExpandedNodeId.ToNodeId(EuromapIds.ImmMesInterfaceType, _namespaces);
        _types.AddSubtype(immType, ObjectTypeIds.BaseObjectType);
        _deviceSet = ExpandedNodeId.ToNodeId(EuromapIds.DeviceSet, _namespaces);
        _imm = Add(_deviceSet, "IMM_1", new QualifiedName("IMM_1", _machine), immType);
        _moulds = Add(_imm, "IMM_1.Moulds", new QualifiedName(EuromapIds.Moulds.Name, (ushort)_namespaces.GetIndex(EuromapIds.Imm2MesNamespace)),
            ObjectTypeIds.BaseObjectType);
        _mouldsVersion = Add(_moulds, "IMM_1.Moulds.NodeVersion", EuromapIds.NodeVersion, VariableTypeIds.PropertyType);
    }

    private string EventItem => "euromap77/ModelChange/" + _imm;

    private string NodeVersionItem => "euromap77/NodeVersion/" + _mouldsVersion;

    private int Discoveries => _views.Browsed.Count(b => b.NodeId == _deviceSet);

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

    private ImmDiscovery Discovery() => new(_views, _attributes, new FakeAsyncTypeTable(_types), _namespaces);

    private Task Start(EuromapSession session, Func<ImmDiscoveryResult, ValueTask>? publish = null)
        => session.StartDiscovery(
            Discovery(),
            _subscription.Subscription,
            (result, _) => publish?.Invoke(result) ?? Record(result),
            ex => _log.LogError(ex, "Discovery of the IMM interfaces of device {DeviceName} failed", "IMM_1"),
            () => _log.LogError("Device {DeviceName} cannot monitor the model changes or the NodeVersion of a container", "IMM_1"));

    private ValueTask Record(ImmDiscoveryResult result)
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
    [Trait("Requirement", "FDS-EMAP-03.1")]
    [Trait("Requirement", "FDS-EMAP-03.10")]
    [Trait("Requirement", "SDS-EMAP-22")]
    [Trait("Requirement", "SDS-EMAP-31")]
    public async Task One_discovery_runs_on_the_session_and_its_completed_result_is_published_once()
    {
        await Start(new EuromapSession());

        var result = Assert.Single(_published);
        Assert.Equal("IMM_1", Assert.Single(result.ImmInterfaces).Name);
        Assert.Equal(1, Discoveries);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.1")]
    [Trait("Requirement", "SDS-EMAP-03")]
    [Trait("Requirement", "SDS-EMAP-22")]
    public async Task Discovery_of_an_ended_session_is_cancelled_publishes_nothing_and_logs_nothing()
    {
        var session = new EuromapSession();
        session.End();

        await Start(session);

        Assert.Empty(_published);
        Assert.Empty(_attributes.Reads);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.10")]
    [Trait("Requirement", "SDS-EMAP-31")]
    [Trait("Requirement", "SDS-OPC-141")]
    public async Task Failed_publish_is_logged_at_error_and_never_faults_the_session()
    {
        await Start(new EuromapSession(), _ => throw new InvalidOperationException("broker channel closed"));

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.14")]
    [Trait("Requirement", "SDS-EMAP-127")]
    public async Task Refused_model_change_and_node_version_items_are_each_logged_at_error_naming_the_device()
    {
        _subscription.Refuse = true;

        await Start(new EuromapSession());

        Assert.Equal(2, _log.Count(LogLevel.Error));
        Assert.All(_log.Entries, e => Assert.Contains("IMM_1", e.Message));
        Assert.Single(_published);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.14")]
    [Trait("Requirement", "SDS-EMAP-127")]
    public async Task Server_rejected_model_change_and_node_version_items_are_reported_once_and_tag_items_never()
    {
        var session = new EuromapSession();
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
    [Trait("Requirement", "FDS-EMAP-03.10")]
    [Trait("Requirement", "SDS-EMAP-124")]
    public async Task Failed_discovery_is_logged_at_error_and_publishes_nothing()
    {
        FailDiscovery();

        await Start(new EuromapSession());

        Assert.Empty(_published);
        Assert.Equal(LogLevel.Error, Assert.Single(_log.Entries).Level);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.7")]
    [Trait("Requirement", "FDS-EMAP-03.8")]
    [Trait("Requirement", "SDS-EMAP-28")]
    [Trait("Requirement", "SDS-EMAP-29")]
    public async Task First_discovery_adds_a_model_change_event_item_on_the_IMM_interface_and_a_value_item_per_container_NodeVersion()
    {
        await Start(new EuromapSession());

        Assert.Equal([EventItem, NodeVersionItem], _subscription.Added.Select(a => a.Name));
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
    [Trait("Requirement", "FDS-EMAP-03.7")]
    [Trait("Requirement", "SDS-EMAP-28")]
    public async Task Model_change_naming_a_container_or_its_child_repeats_the_discovery_and_publishes_again()
    {
        var session = new EuromapSession();
        await Start(session);

        await session.OnEvent(EventItem, ModelChange(_moulds));
        await session.OnEvent(EventItem, ModelChange(_mouldsVersion));

        Assert.Equal(3, Discoveries);
        Assert.Equal(3, _published.Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.7")]
    [Trait("Requirement", "SDS-EMAP-28")]
    public async Task Model_change_naming_a_node_outside_the_containers_or_from_another_item_does_not_repeat_the_discovery()
    {
        var session = new EuromapSession();
        await Start(session);

        await session.OnEvent(EventItem, ModelChange(_imm));
        await session.OnEvent("other", ModelChange(_moulds));
        await session.OnEvent(EventItem, []);

        Assert.Equal(1, Discoveries);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.7")]
    [Trait("Requirement", "SDS-EMAP-28")]
    public async Task Model_change_naming_a_container_child_found_by_a_repeated_discovery_repeats_it_again()
    {
        var session = new EuromapSession();
        await Start(session);
        var mould = Add(_moulds, "IMM_1.Moulds.Mould_1", new QualifiedName("Mould_1", _machine), ObjectTypeIds.BaseObjectType);
        await session.OnEvent(EventItem, ModelChange(_moulds));

        await session.OnEvent(EventItem, ModelChange(mould));

        Assert.Equal(3, Discoveries);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.8")]
    [Trait("Requirement", "SDS-EMAP-29")]
    public async Task NodeVersion_change_after_the_first_notification_repeats_the_discovery()
    {
        var session = new EuromapSession();
        await Start(session);

        await session.OnDataChange(NodeVersionItem);
        Assert.Equal(1, Discoveries);

        await session.OnDataChange(NodeVersionItem);
        await session.OnDataChange(NodeVersionItem);
        Assert.Equal(3, Discoveries);
        Assert.Equal(3, _published.Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.8")]
    [Trait("Requirement", "SDS-EMAP-29")]
    public async Task Value_of_an_unknown_item_does_not_repeat_the_discovery()
    {
        var session = new EuromapSession();
        await Start(session);

        await session.OnDataChange("other");
        await session.OnDataChange("other");
        await session.OnDataChange(null);

        Assert.Equal(1, Discoveries);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.10")]
    [Trait("Requirement", "SDS-EMAP-124")]
    public async Task Failed_repeated_discovery_is_logged_at_error_and_publishes_nothing()
    {
        var session = new EuromapSession();
        await Start(session);
        FailDiscovery();

        await session.OnEvent(EventItem, ModelChange(_moulds));

        Assert.Single(_published);
        Assert.Equal(LogLevel.Error, Assert.Single(_log.Entries).Level);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.7")]
    [Trait("Requirement", "FDS-EMAP-03.8")]
    [Trait("Requirement", "SDS-EMAP-30")]
    public async Task Repeated_discoveries_of_one_IMM_interface_run_one_after_the_other()
    {
        var session = new EuromapSession();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstRepeatPublishing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var discoveriesWhenReleased = 0;
        await Start(session, async result =>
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
    [Trait("Requirement", "FDS-EMAP-03.8")]
    [Trait("Requirement", "SDS-EMAP-03")]
    [Trait("Requirement", "SDS-EMAP-29")]
    public async Task Changes_after_the_session_ended_repeat_nothing()
    {
        var session = new EuromapSession();
        await Start(session);
        await session.OnDataChange(NodeVersionItem);
        session.End();

        await session.OnDataChange(NodeVersionItem);
        await session.OnEvent(EventItem, ModelChange(_moulds));

        Assert.Equal(1, Discoveries);
        Assert.Empty(_log.Entries);
    }
}
