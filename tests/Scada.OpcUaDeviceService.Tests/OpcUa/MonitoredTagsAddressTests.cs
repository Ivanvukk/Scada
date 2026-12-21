using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using static Scada.OpcUaDeviceService.Tests.Fakes.NodeFixtures;
using static Scada.OpcUaDeviceService.Tests.OpcUa.MonitoredTagsFixtures;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

/// <summary>
/// Namespace URI and browse path resolution of <see cref="MonitoredTags"/>, and the NodeId it stores per tag.
/// </summary>
public sealed class MonitoredTagsAddressTests : IAsyncDisposable
{
    private readonly PipelineFactory _factory = new();
    private TagValuePipeline? _started;

    private async Task StartAsync(TagValuePipeline pipeline)
    {
        await pipeline.StartAsync(CancellationToken.None);
        _started = pipeline;
    }

    public async ValueTask DisposeAsync()
    {
        if (_started is not null)
        {
            await _started.StopAsync(CancellationToken.None);
            _started.Dispose();
        }
    }

    private Task<TagValueChanged> NextBadAsync() => NextBad(_factory);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 4)]
    [Trait("Requirement", "FDS-CMP-01.1")]
    [Trait("Requirement", "FDS-CMP-01.2")]
    [Trait("Requirement", "SDS-CMP-13")]
    [Trait("Requirement", "SDS-CMP-14")]
    [Trait("Requirement", "SDS-OPC-369")]
    [Trait("Requirement", "SDS-OPC-373")]
    public async Task Namespace_uri_address_is_monitored_at_the_namespace_index_of_the_current_session(int extraBefore, ushort expectedIndex)
    {
        var monitored = CreateTags(_factory.Create(), namespaceUris: NamespacesWith(extraBefore));
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        tag.Address = $"nsu={MachineNamespace};s=Level";

        await monitored.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        var options = Assert.Single(subscription.Added).Options;
        Assert.Equal(new NodeId("Level", expectedIndex), options.StartNodeId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-01.3")]
    [Trait("Requirement", "FDS-CMP-01.4")]
    [Trait("Requirement", "FDS-CMP-01.5")]
    [Trait("Requirement", "SDS-CMP-17")]
    [Trait("Requirement", "SDS-CMP-18")]
    [Trait("Requirement", "SDS-CMP-19")]
    [Trait("Requirement", "SDS-OPC-74")]
    public async Task Unknown_namespace_uri_is_logged_published_bad_and_the_other_tags_are_still_monitored()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var monitored = CreateTags(pipeline, logger: log, namespaceUris: NamespacesWith(1));
        var subscription = new RecordingSubscription();
        var unknown = ValidTag();
        unknown.Name = "Unknown";
        unknown.Address = "nsu=urn:not-on-this-server;s=Level";
        var next = ValidTag();
        next.Address = $"nsu={MachineNamespace};s=Level";

        await monitored.AddTagAsync(subscription.Subscription, unknown, CancellationToken.None);
        await monitored.AddTagAsync(subscription.Subscription, next, CancellationToken.None);

        Assert.Equal([next.Id.ToString()], subscription.Added.Select(a => a.Name));
        Assert.Equal(new TagValueChanged(unknown.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
        var properties = log.Properties.Single(p => p.Any(kv => kv.Key == "Address"));
        Assert.Equal(("Unknown", unknown.Id, unknown.Address),
            ((string)properties.First(kv => kv.Key == "TagName").Value!, (Guid)properties.First(kv => kv.Key == "TagId").Value!,
                (string)properties.First(kv => kv.Key == "Address").Value!));
    }

    private const string DiNamespace = "http://opcfoundation.org/UA/DI/";
    private static readonly NodeId ImmNode = new("IMM_1", 1);
    private static readonly NodeId StateNode = new("IMM_1.Status.State", 1);

    private (MonitoredTags Monitored, FakeViewServices Views, ListLogger<OpcUaConnection> Log) BrowsePathTags(TagValuePipeline pipeline)
    {
        var log = new ListLogger<OpcUaConnection>();
        var table = NamespacesWith(0);
        table.GetIndexOrAppend(DiNamespace);
        var views = new FakeViewServices();
        var monitored = CreateTags(pipeline, logger: log, namespaceUris: table, views: views);
        return (monitored, views, log);
    }

    private static Tag BrowsePathTag(string name = "State")
    {
        var tag = ValidTag();
        tag.Name = name;
        tag.Address = $"imm=IMM_1/{MachineNamespace}#Status/State";
        return tag;
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.1")]
    [Trait("Requirement", "FDS-CMP-02.2")]
    [Trait("Requirement", "SDS-CMP-20")]
    [Trait("Requirement", "SDS-CMP-25")]
    [Trait("Requirement", "SDS-CMP-22")]
    [Trait("Requirement", "SDS-CMP-112")]
    public async Task Browse_path_is_translated_from_the_imm_interface_and_its_target_is_monitored()
    {
        var (monitored, views, _) = BrowsePathTags(_factory.Create());
        views.Children.Add(FakeViewServices.Child("IMM_0", 1, new NodeId("IMM_0", 1)));
        views.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
        views.Translation = FakeViewServices.Targets(StateNode);
        var subscription = new RecordingSubscription();

        await monitored.AddTagAsync(subscription.Subscription, BrowsePathTag(), CancellationToken.None);

        Assert.Equal(StateNode, Assert.Single(subscription.Added).Options.StartNodeId);
        var browsed = Assert.Single(views.Browsed);
        Assert.Equal((new NodeId(5001u, 2), ReferenceTypeIds.HierarchicalReferences, true), (browsed.NodeId, browsed.ReferenceTypeId, browsed.IncludeSubtypes));
        var translated = Assert.Single(views.Translated);
        Assert.Equal(ImmNode, translated.StartingNode);
        Assert.Equal([new QualifiedName("Status", 1), new QualifiedName("State", 1)], translated.RelativePath.Elements.Span.ToArray().Select(e => e.TargetName));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.2")]
    [Trait("Requirement", "SDS-CMP-25")]
    public async Task Browse_path_is_resolved_again_on_every_add()
    {
        var (monitored, views, _) = BrowsePathTags(_factory.Create());
        views.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
        views.Translation = FakeViewServices.Targets(StateNode);
        var tag = BrowsePathTag();
        await monitored.AddTagAsync(new RecordingSubscription().Subscription, tag, CancellationToken.None);
        var moved = new NodeId("IMM_1.Status.State.Moved", 1);
        views.Translation = FakeViewServices.Targets(moved);
        var next = new RecordingSubscription();

        await monitored.AddTagAsync(next.Subscription, tag, CancellationToken.None);

        Assert.Equal(2, views.Translated.Count);
        Assert.Equal(moved, Assert.Single(next.Added).Options.StartNodeId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.1")]
    [Trait("Requirement", "SDS-CMP-22")]
    public async Task Imm_interface_is_matched_by_name_ignoring_its_namespace()
    {
        var (monitored, views, _) = BrowsePathTags(_factory.Create());
        var immInOtherNamespace = new NodeId("IMM_1", 2);
        views.Children.Add(FakeViewServices.Child("IMM_1", 2, immInOtherNamespace));
        views.Translation = FakeViewServices.Targets(StateNode);

        await monitored.AddTagAsync(new RecordingSubscription().Subscription, BrowsePathTag(), CancellationToken.None);

        Assert.Equal(immInOtherNamespace, Assert.Single(views.Translated).StartingNode);
    }

    public static TheoryData<string, Action<FakeViewServices>> UnresolvedBrowsePaths() => new()
    {
        { "SDS-CMP-22 no IMM interface of that name", v => v.Children.Add(FakeViewServices.Child("IMM_2", 1, new NodeId("IMM_2", 1))) },
        {
            "SDS-CMP-22 two IMM interfaces of that name", v =>
            {
                v.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
                v.Children.Add(FakeViewServices.Child("IMM_1", 2, new NodeId("IMM_1", 2)));
                v.Translation = FakeViewServices.Targets(StateNode);
            }
        },
        {
            "SDS-CMP-26 Bad translate result", v =>
            {
                v.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
                v.Translation = new BrowsePathResult { StatusCode = StatusCodes.BadNoMatch };
            }
        },
        {
            "SDS-CMP-26 two targets", v =>
            {
                v.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
                v.Translation = FakeViewServices.Targets(StateNode, new NodeId("Other", 1));
            }
        },
        {
            "SDS-CMP-26 no target", v =>
            {
                v.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
                v.Translation = FakeViewServices.Targets();
            }
        }
    };

    [Theory]
    [MemberData(nameof(UnresolvedBrowsePaths))]
    [Trait("Requirement", "FDS-CMP-02.3")]
    [Trait("Requirement", "FDS-CMP-02.4")]
    [Trait("Requirement", "FDS-CMP-02.5")]
    [Trait("Requirement", "SDS-CMP-22")]
    [Trait("Requirement", "SDS-CMP-26")]
    [Trait("Requirement", "SDS-CMP-27")]
    [Trait("Requirement", "SDS-CMP-19")]
    [Trait("Requirement", "SDS-OPC-74")]
    public async Task Unresolved_browse_path_is_logged_published_bad_and_the_other_tags_are_still_monitored(string reason, Action<FakeViewServices> arrange)
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (monitored, views, log) = BrowsePathTags(pipeline);
        arrange(views);
        var subscription = new RecordingSubscription();
        var unresolved = BrowsePathTag("Unresolved");
        var next = ValidTag();

        await monitored.AddTagAsync(subscription.Subscription, unresolved, CancellationToken.None);
        await monitored.AddTagAsync(subscription.Subscription, next, CancellationToken.None);

        Assert.Equal([next.Id.ToString()], subscription.Added.Select(a => a.Name));
        Assert.Equal(new TagValueChanged(unresolved.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
        var properties = log.Properties.Single(p => p.Any(kv => kv.Key == "Address"));
        Assert.Equal(("Unresolved", unresolved.Id, unresolved.Address),
            ((string)properties.First(kv => kv.Key == "TagName").Value!, (Guid)properties.First(kv => kv.Key == "TagId").Value!,
                (string)properties.First(kv => kv.Key == "Address").Value!));
        Assert.NotEmpty(reason);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.3")]
    [Trait("Requirement", "FDS-CMP-02.4")]
    [Trait("Requirement", "SDS-CMP-26")]
    [Trait("Requirement", "SDS-CMP-27")]
    [Trait("Requirement", "SDS-CMP-24")]
    public async Task Browse_path_with_an_unknown_namespace_uri_is_not_resolved_and_not_translated()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (monitored, views, log) = BrowsePathTags(pipeline);
        views.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
        var subscription = new RecordingSubscription();
        var tag = BrowsePathTag();
        tag.Address = "imm=IMM_1/urn:not-on-this-server#Status";

        await monitored.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        Assert.Empty(subscription.Added);
        Assert.Empty(views.Translated);
        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.6")]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "SDS-CMP-23")]
    [Trait("Requirement", "SDS-OPC-73")]
    public async Task Browse_path_with_invalid_syntax_takes_the_invalid_address_path()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (monitored, views, _) = BrowsePathTags(pipeline);
        var subscription = new RecordingSubscription();
        var tag = BrowsePathTag();
        tag.Address = $"imm=IMM_1/{MachineNamespace}Status";

        await monitored.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        Assert.Empty(subscription.Added);
        Assert.Empty(views.Browsed);
        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.8")]
    [Trait("Requirement", "SDS-CMP-117")]
    [Trait("Requirement", "SDS-OPC-74")]
    public async Task Failing_browse_path_resolution_sends_only_that_tag_to_the_tag_error_path()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (monitored, views, log) = BrowsePathTags(pipeline);
        views.BrowseFailure = new ServiceResultException(StatusCodes.BadNodeIdUnknown);
        var subscription = new RecordingSubscription();
        var failing = BrowsePathTag("Failing");
        var next = ValidTag();

        await monitored.AddTagAsync(subscription.Subscription, failing, CancellationToken.None);
        await monitored.AddTagAsync(subscription.Subscription, next, CancellationToken.None);

        Assert.Equal([next.Id.ToString()], subscription.Added.Select(a => a.Name));
        Assert.Equal(new TagValueChanged(failing.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        var error = Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
        Assert.Same(views.BrowseFailure, error.Exception);
        Assert.Contains(log.Properties, p => p.Any(kv => kv.Key == "DeviceName"));
    }

    public static TheoryData<string> ConnectionLosses() => new()
    {
        "OperationCanceled",
        nameof(StatusCodes.BadSessionIdInvalid),
        nameof(StatusCodes.BadConnectionClosed),
        nameof(StatusCodes.BadSecureChannelClosed),
        nameof(StatusCodes.BadNotConnected),
        nameof(StatusCodes.BadTimeout)
    };

    private static Exception ConnectionLoss(string loss) => loss switch
    {
        "OperationCanceled" => new OperationCanceledException(),
        nameof(StatusCodes.BadSessionIdInvalid) => new ServiceResultException(StatusCodes.BadSessionIdInvalid),
        nameof(StatusCodes.BadConnectionClosed) => new ServiceResultException(StatusCodes.BadConnectionClosed),
        nameof(StatusCodes.BadSecureChannelClosed) => new ServiceResultException(StatusCodes.BadSecureChannelClosed),
        nameof(StatusCodes.BadNotConnected) => new ServiceResultException(StatusCodes.BadNotConnected),
        _ => new ServiceResultException(StatusCodes.BadTimeout)
    };

    [Theory]
    [MemberData(nameof(ConnectionLosses))]
    [Trait("Requirement", "FDS-CMP-02.8")]
    [Trait("Requirement", "SDS-CMP-117")]
    public async Task Session_loss_or_cancellation_while_resolving_a_browse_path_fails_the_attempt(string loss)
    {
        var (monitored, views, _) = BrowsePathTags(_factory.Create());
        views.BrowseFailure = ConnectionLoss(loss);
        var subscription = new RecordingSubscription();

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => monitored.AddTagAsync(subscription.Subscription, BrowsePathTag(), CancellationToken.None).AsTask());

        Assert.Same(views.BrowseFailure, thrown);
        Assert.Empty(subscription.Added);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-01.1")]
    [Trait("Requirement", "FDS-CMP-01.2")]
    [Trait("Requirement", "FDS-CMP-02.1")]
    [Trait("Requirement", "SDS-CMP-109")]
    public async Task Node_id_resolved_from_a_namespace_uri_or_a_browse_path_is_stored_for_the_tag()
    {
        var (monitored, views, _) = BrowsePathTags(_factory.Create());
        views.Children.Add(FakeViewServices.Child("IMM_1", 1, ImmNode));
        views.Translation = FakeViewServices.Targets(StateNode);
        var browsePath = BrowsePathTag();
        var namespaceUri = ValidTag();
        namespaceUri.Address = $"nsu={MachineNamespace};s=Level";

        await monitored.AddTagAsync(new RecordingSubscription().Subscription, browsePath, CancellationToken.None);
        await monitored.AddTagAsync(new RecordingSubscription().Subscription, namespaceUri, CancellationToken.None);

        Assert.True(monitored.TryGetNodeId(browsePath.Id, out var browsePathNode));
        Assert.Equal(StateNode, browsePathNode);
        Assert.True(monitored.TryGetNodeId(namespaceUri.Id, out var namespaceUriNode));
        Assert.Equal(new NodeId("Level", 1), namespaceUriNode);
        Assert.Single(views.Translated);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-02.3")]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "SDS-CMP-109")]
    [Trait("Requirement", "SDS-OPC-353")]
    public async Task Unresolved_or_removed_tag_has_no_stored_node_id()
    {
        var (monitored, _, _) = BrowsePathTags(_factory.Create());
        var subscription = new RecordingSubscription();
        var unresolved = BrowsePathTag();
        var removed = ValidTag();
        await monitored.ApplyTagsAsync(subscription.Subscription, [unresolved, removed], CancellationToken.None);
        Assert.True(monitored.TryGetNodeId(removed.Id, out _));

        await monitored.ApplyTagsAsync(subscription.Subscription, [unresolved], CancellationToken.None);

        Assert.False(monitored.TryGetNodeId(unresolved.Id, out _));
        Assert.False(monitored.TryGetNodeId(removed.Id, out _));
    }
}
