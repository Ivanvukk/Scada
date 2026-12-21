using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using Scada.OpcUaDeviceService.Tests.Fakes;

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
    private readonly NodeId _deviceSet;
    private readonly NodeId _imm;
    private readonly NodeId _moulds;
    private readonly NodeId _mouldsVersion;
    private readonly ushort _machine;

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
        _deviceSet = ExpandedNodeId.ToNodeId(DiIds.DeviceSet, _namespaces);
        _imm = Add(_deviceSet, "IMM_1", new QualifiedName("IMM_1", _machine), immType);
        _moulds = Add(_imm, "IMM_1.Moulds", new QualifiedName(EuromapIds.Moulds.Name, (ushort)_namespaces.GetIndex(EuromapIds.Imm2MesNamespace)),
            ObjectTypeIds.BaseObjectType);
        _mouldsVersion = Add(_moulds, "IMM_1.Moulds.NodeVersion", InterfaceDiscovery.NodeVersion, VariableTypeIds.PropertyType);
    }

    private string EventItem => "companion/ModelChange/" + _imm;

    private string NodeVersionItem => "companion/NodeVersion/" + _mouldsVersion;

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

    private InterfaceDiscovery Discovery() => new(Euromap77Profile.Instance, _views, _attributes, new FakeAsyncTypeTable(_types), _namespaces);

    private CompanionSession NewSession(Func<DiscoveryResult, ValueTask>? publish = null)
        => new(Euromap77Profile.Instance, Discovery(), (result, _) => publish?.Invoke(result) ?? Record(result), _log, "IMM_1");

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

        Assert.Equal(2, _log.Count(LogLevel.Error));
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

        Assert.Equal(["companion/ModelChange/" + _imm, "companion/NodeVersion/" + _mouldsVersion],
            _subscription.Added.Select(a => a.Name));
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
        Assert.Equal(LogLevel.Error, Assert.Single(_log.Entries).Level);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.6")]
    [Trait("Requirement", "FDS-CMP-03.7")]
    [Trait("Requirement", "SDS-CMP-36")]
    [Trait("Requirement", "SDS-CMP-37")]
    public async Task First_discovery_adds_a_model_change_event_item_on_the_IMM_interface_and_a_value_item_per_container_NodeVersion()
    {
        await Start(NewSession());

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
        var idle = NewSession();
        await Start(idle);
        idle.End();
        idle.End();

        var busy = NewSession();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _views.BeforeBrowse = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
        };
        var discovery = Start(busy);
        await entered.Task;
        busy.End();
        busy.End();
        release.SetResult();
        await discovery;
        await busy.OnDataChange(NodeVersionItem);
        await busy.OnEvent(EventItem, ModelChange(_moulds));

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
}
