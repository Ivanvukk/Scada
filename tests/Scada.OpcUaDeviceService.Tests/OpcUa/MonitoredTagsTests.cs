using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Opc.Ua;
using Opc.Ua.Client.Subscriptions;
using Opc.Ua.Client.Subscriptions.MonitoredItems;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using static Scada.OpcUaDeviceService.Tests.Fakes.NodeFixtures;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class MonitoredTagsTests : IAsyncDisposable
{
    private readonly PipelineFactory _factory = new();
    private TagValuePipeline? _started;

    private static MonitoredTags CreateTags(TagValuePipeline pipeline, ILogger? logger = null, NamespaceTable? namespaceUris = null,
        IViewServiceSetClientMethods? views = null, IAttributeServiceSetClientMethods? attributes = null, bool readValueKinds = false)
        => new(namespaceUris ?? new NamespaceTable(), views ?? new FakeViewServices(), attributes ?? new FakeAttributeServices(), AnalogTypes,
            readValueKinds, null, string.Empty, pipeline, _ => { }, logger ?? NullLogger.Instance);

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

    private static DataValueChange Change(Tag tag, DataValue value, Exception? nameFailure = null)
        => new(new FakeMonitoredItem(tag.Id.ToString(), nameFailure), value, null!);

    // The value processing is synchronous, so the returned task is complete once it returns.
    private ValueTask Notify(MonitoredTags monitored, params DataValueChange[] changes)
    {
        monitored.ProcessValues(changes, 1, _factory.Now, _factory.Now);
        return ValueTask.CompletedTask;
    }

    private static MonitoredItemOptions ItemOptions(OpcUaSettings? settings)
        => MonitoredTags.ItemOptions(new MonitoredItemOptions { StartNodeId = NodeId.Parse("ns=2;s=Level") },
            new Tag { ScanRate = 250 }, settings);

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.8")]
    [Trait("Requirement", "FDS-OPC-10.9")]
    [Trait("Requirement", "SDS-OPC-258")]
    [Trait("Requirement", "SDS-OPC-259")]
    [Trait("Requirement", "SDS-OPC-371")]
    public void Configured_queue_size_and_overflow_policy_are_requested_for_the_monitored_item()
    {
        var discardOldest = ItemOptions(new OpcUaSettings { QueueSize = 10, DiscardOldest = true });
        var discardNewest = ItemOptions(new OpcUaSettings { QueueSize = 1, DiscardOldest = false });

        Assert.Equal((10u, true), (discardOldest.QueueSize, discardOldest.DiscardOldest));
        Assert.Equal((1u, false), (discardNewest.QueueSize, discardNewest.DiscardOldest));
        Assert.Equal(TimeSpan.FromMilliseconds(250), discardOldest.SamplingInterval);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.10")]
    [Trait("Requirement", "FDS-OPC-10.11")]
    [Trait("Requirement", "SDS-OPC-258")]
    [Trait("Requirement", "SDS-OPC-259")]
    public void Unconfigured_queue_size_and_overflow_policy_keep_the_sdk_defaults()
    {
        var defaults = new MonitoredItemOptions { StartNodeId = NodeId.Parse("ns=2;s=Level") };

        var options = ItemOptions(new OpcUaSettings());

        Assert.Equal((defaults.QueueSize, defaults.DiscardOldest), (options.QueueSize, options.DiscardOldest));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.1")]
    [Trait("Requirement", "FDS-OPC-22.9")]
    [Trait("Requirement", "SDS-OPC-66")]
    [Trait("Requirement", "SDS-OPC-260")]
    [Trait("Requirement", "SDS-OPC-185")]
    public async Task One_thousand_active_tags_are_all_added_as_monitored_items()
    {
        var monitored = CreateTags(_factory.Create());
        var subscription = new RecordingSubscription();
        var tags = Enumerable.Range(0, 1000).Select(i => new Tag { Id = Guid.NewGuid(), Address = $"ns=2;i={i + 1}", ScanRate = 1000 }).ToList();

        foreach (var tag in tags)
        {
            await monitored.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);
        }

        Assert.Equal(tags.Select(t => t.Id.ToString()), subscription.Added.Select(a => a.Name));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.4")]
    [Trait("Requirement", "FDS-OPC-22.4")]
    [Trait("Requirement", "SDS-OPC-197")]
    [Trait("Requirement", "SDS-OPC-99")]
    public async Task Notification_callback_returns_synchronously_while_the_broker_never_confirms()
    {
        _factory.Publisher.Gate = _ => new TaskCompletionSource().Task;
        var pipeline = _factory.Create(queueCapacity: 2, maxBatchSize: 1);
        await StartAsync(pipeline);
        var monitored = CreateTags(pipeline);
        var tags = Enumerable.Range(0, 5).Select(_ => PipelineFactory.NewTag()).ToList();
        tags.ForEach(monitored.TrackTag);

        for (var round = 0; round < 3; round++)
        {
            var changes = tags.Select(t => Change(t, PipelineFactory.Good(new Variant(round * 10.0), _factory.Now))).ToArray();

            var result = Notify(monitored, changes);

            Assert.True(result.IsCompletedSuccessfully);
        }

        await _factory.Publisher.NextBatchAsync();
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.6")]
    [Trait("Requirement", "SDS-OPC-138")]
    public async Task Failure_processing_one_value_does_not_stop_the_other_values_of_the_notification()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var monitored = CreateTags(pipeline);
        var first = PipelineFactory.NewTag();
        var broken = PipelineFactory.NewTag();
        var last = PipelineFactory.NewTag();
        monitored.TrackTag(first);
        monitored.TrackTag(broken);
        monitored.TrackTag(last);

        var result = Notify(monitored,
            Change(first, PipelineFactory.Good(new Variant(1.0), _factory.Now)),
            Change(broken, PipelineFactory.Good(new Variant(2.0), _factory.Now), new InvalidOperationException("broken item")),
            Change(last, PipelineFactory.Good(new Variant(3.0), _factory.Now)));

        Assert.True(result.IsCompletedSuccessfully);
        var published = new List<Guid>();
        while (published.Count < 2)
        {
            published.AddRange((await _factory.Publisher.NextBatchAsync()).Select(m => m.TagId));
        }

        Assert.Equal(new[] { first.Id, last.Id }.Order(), published.Order());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "FDS-OPC-22.4")]
    [Trait("Requirement", "SDS-OPC-91")]
    [Trait("Requirement", "SDS-OPC-99")]
    [Trait("Requirement", "SDS-OPC-157")]
    public async Task Notification_value_is_processed_and_published_by_the_value_reader()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var monitored = CreateTags(pipeline);
        var tag = PipelineFactory.NewTag(DataType.Int32);
        monitored.TrackTag(tag);

        await Notify(monitored, Change(tag, PipelineFactory.Good(new Variant(41.5), _factory.Now)));

        var batch = await _factory.Publisher.NextBatchAsync();
        Assert.Equal(42, Assert.Single(batch).Value);
    }
    private async Task<TagValueChanged> NextBadAsync()
    {
        var batch = await _factory.Publisher.NextBatchAsync();
        return Assert.Single(batch);
    }

    private static Tag ValidTag() => new() { Id = Guid.NewGuid(), Name = "T", Address = "ns=2;s=Level", ScanRate = 250 };

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.4")]
    [Trait("Requirement", "SDS-OPC-69")]
    [Trait("Requirement", "SDS-OPC-328")]
    public async Task First_value_on_a_new_connection_is_published_regardless_of_deadband()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var tag = PipelineFactory.NewTag(DataType.Double, deadband: 100);
        var first = CreateTags(pipeline);
        first.TrackTag(tag);
        await Notify(first, Change(tag, PipelineFactory.Good(new Variant(5.0), _factory.Now)));
        Assert.Equal(5.0, Assert.Single(await _factory.Publisher.NextBatchAsync()).Value);
        // The next attempt resets the filter before it adds new monitored items to its new subscription.
        _factory.Filter.Reset();
        var next = CreateTags(pipeline);
        next.TrackTag(tag);

        await Notify(next, Change(tag, PipelineFactory.Good(new Variant(5.0), _factory.Now)));

        Assert.Equal(5.0, Assert.Single(await _factory.Publisher.NextBatchAsync()).Value);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.3")]
    [Trait("Requirement", "FDS-OPC-10.7")]
    [Trait("Requirement", "FDS-OPC-22.5")]
    [Trait("Requirement", "SDS-OPC-68")]
    [Trait("Requirement", "SDS-OPC-72")]
    [Trait("Requirement", "SDS-OPC-158")]
    public async Task Monitored_item_samples_the_value_attribute_of_the_tag_address_at_the_scan_rate()
    {
        var monitored = CreateTags(_factory.Create());
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        tag.ScanRate = 50;

        await monitored.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        var options = Assert.Single(subscription.Added).Options;
        Assert.Equal(NodeId.Parse("ns=2;s=Level"), options.StartNodeId);
        Assert.Equal(Attributes.Value, options.AttributeId);
        Assert.Equal(TimeSpan.FromMilliseconds(50), options.SamplingInterval);
    }

    public static TheoryData<string, Action<Tag>> InvalidTags() => new()
    {
        { "FDS-OPC-02.9", t => t.ScanRate = 0 },
        { "FDS-OPC-02.9", t => t.ScanRate = -5 },
        { "FDS-OPC-02.10", t => t.Deadband = -0.1 },
        { "FDS-OPC-14.4", t => (t.RawMin, t.RawMax, t.ScaledMin, t.ScaledMax) = (10, 10, 0, 100) },
        { "FDS-OPC-14.5", t => (t.RawMin, t.RawMax) = (0, 10) },
        { "FDS-OPC-14.15", t => t.ScaledMax = 100 }
    };

    [Theory]
    [MemberData(nameof(InvalidTags))]
    [Trait("Requirement", "FDS-OPC-02.9")]
    [Trait("Requirement", "FDS-OPC-02.10")]
    [Trait("Requirement", "FDS-OPC-11.6")]
    [Trait("Requirement", "FDS-OPC-11.7")]
    [Trait("Requirement", "FDS-OPC-14.4")]
    [Trait("Requirement", "FDS-OPC-14.5")]
    [Trait("Requirement", "FDS-OPC-14.15")]
    [Trait("Requirement", "SDS-OPC-15")]
    [Trait("Requirement", "SDS-OPC-169")]
    [Trait("Requirement", "SDS-OPC-170")]
    [Trait("Requirement", "SDS-OPC-361")]
    public async Task Invalid_tag_is_published_bad_with_no_value_and_not_monitored(string rule, Action<Tag> makeInvalid)
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var monitored = CreateTags(pipeline, logger: log);
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        makeInvalid(tag);

        await monitored.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        Assert.Empty(subscription.Added);
        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(tag.Id.ToString()));
        Assert.NotEmpty(rule);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "FDS-OPC-11.2")]
    [Trait("Requirement", "FDS-OPC-11.3")]
    [Trait("Requirement", "SDS-OPC-73")]
    [Trait("Requirement", "SDS-OPC-74")]
    [Trait("Requirement", "SDS-OPC-75")]
    public async Task Invalid_address_is_logged_published_bad_and_the_other_tags_are_still_monitored()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var monitored = CreateTags(pipeline, logger: log);
        var subscription = new RecordingSubscription();
        var broken = ValidTag();
        broken.Name = "Broken";
        broken.Address = "ns=x;q=?";
        var next = ValidTag();

        await monitored.AddTagAsync(subscription.Subscription, broken, CancellationToken.None);
        await monitored.AddTagAsync(subscription.Subscription, next, CancellationToken.None);

        Assert.Equal([next.Id.ToString()], subscription.Added.Select(a => a.Name));
        Assert.Equal(new TagValueChanged(broken.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        var error = Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
        Assert.NotNull(error.Exception);
        var properties = log.Properties.Single(p => p.Any(kv => kv.Key == "Address"));
        Assert.Equal(("Broken", broken.Id, "ns=x;q=?"),
            ((string)properties.First(kv => kv.Key == "TagName").Value!, (Guid)properties.First(kv => kv.Key == "TagId").Value!,
                (string)properties.First(kv => kv.Key == "Address").Value!));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "FDS-OPC-11.5")]
    [Trait("Requirement", "SDS-OPC-276")]
    [Trait("Requirement", "SDS-OPC-277")]
    [Trait("Requirement", "SDS-OPC-371")]
    public async Task Refused_monitored_item_is_logged_and_published_bad()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var monitored = CreateTags(pipeline, logger: log);
        var subscription = new RecordingSubscription { Refuse = true };
        var tag = ValidTag();

        await monitored.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);

        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        Assert.Contains(log.Properties, p => p.Any(kv => kv.Key == "StatusCode") && p.Any(kv => kv.Key == "TagId" && Equals(kv.Value, tag.Id)));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "FDS-OPC-11.5")]
    [Trait("Requirement", "SDS-OPC-284")]
    [Trait("Requirement", "SDS-OPC-277")]
    [Trait("Requirement", "SDS-OPC-288")]
    public async Task Item_rejected_by_the_server_is_logged_with_its_status_code_published_bad_and_removed()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var monitored = CreateTags(pipeline, logger: log);
        var subscription = new RecordingSubscription();
        var rejected = ValidTag();
        var accepted = ValidTag();
        await monitored.ApplyTagsAsync(subscription.Subscription, [rejected, accepted], CancellationToken.None);
        subscription.Reject(rejected.Id.ToString(), StatusCodes.BadNodeIdUnknown);

        monitored.ReportRejectedItems(subscription.Items);
        monitored.ReportRejectedItems(subscription.Items);

        Assert.Equal(new TagValueChanged(rejected.Id, null, Quality.Bad, _factory.Now), await NextBadAsync());
        var entry = Assert.Single(log.Properties, p => p.Any(kv => kv.Key == "StatusCode"));
        Assert.Contains("BadNodeIdUnknown", entry.First(kv => kv.Key == "StatusCode").Value?.ToString());
        Assert.Equal(1, log.Count(LogLevel.Error));
        Assert.Equal([accepted.Id.ToString()], subscription.Names);
    }
    private int BadCount(Tag tag)
        => _factory.Publisher.PriorityBatches.SelectMany(b => b).Count(m => m.TagId == tag.Id && m.Quality == Quality.Bad);

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "SDS-OPC-33")]
    [Trait("Requirement", "SDS-OPC-74")]
    [Trait("Requirement", "SDS-OPC-254")]
    [Trait("Requirement", "SDS-OPC-283")]
    [Trait("Requirement", "SDS-OPC-284")]
    [Trait("Requirement", "SDS-OPC-287")]
    [Trait("Requirement", "SDS-OPC-370")]
    public async Task Applying_the_same_tag_configuration_twice_reports_each_error_tag_once()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var monitored = CreateTags(pipeline, logger: log);
        var subscription = new RecordingSubscription();
        var invalid = ValidTag();
        invalid.ScanRate = 0;
        var badAddress = ValidTag();
        badAddress.Address = "ns=x;q=?";
        var rejected = ValidTag();
        IReadOnlyList<Tag> tags = [invalid, badAddress, rejected];
        await monitored.ApplyTagsAsync(subscription.Subscription, tags, CancellationToken.None);
        subscription.Reject(rejected.Id.ToString(), StatusCodes.BadNodeIdUnknown);
        monitored.ReportRejectedItems(subscription.Items);

        await monitored.ApplyTagsAsync(subscription.Subscription, tags, CancellationToken.None);

        // The Bad reader publishes in order, so a confirmed sentinel means every earlier Bad was published.
        await pipeline.PublishTagErrorAsync(ValidTag()).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, log.Count(LogLevel.Error));
        Assert.Equal((1, 1, 1), (BadCount(invalid), BadCount(badAddress), BadCount(rejected)));
        Assert.Single(subscription.Added);
        Assert.Empty(subscription.Names);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-254")]
    [Trait("Requirement", "SDS-OPC-287")]
    public async Task Removed_error_tag_is_not_republished_when_the_broker_becomes_available()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var monitored = CreateTags(pipeline);
        var subscription = new RecordingSubscription();
        var invalid = ValidTag();
        invalid.ScanRate = 0;
        var valid = ValidTag();
        valid.DataType = DataType.Double;
        await monitored.ApplyTagsAsync(subscription.Subscription, [invalid, valid], CancellationToken.None);
        Assert.Equal(invalid.Id, (await NextBadAsync()).TagId);
        await Notify(monitored, Change(valid, PipelineFactory.Good(new Variant(1.0), _factory.Now)));
        Assert.Equal(valid.Id, Assert.Single(await _factory.Publisher.NextBatchAsync()).TagId);

        await monitored.ApplyTagsAsync(subscription.Subscription, [valid], CancellationToken.None);
        _factory.Publisher.RaiseBrokerAvailable();
        // A later value queues behind every republished value, so the batches up to it hold the whole republish.
        await Notify(monitored, Change(valid, PipelineFactory.Good(new Variant(2.0), _factory.Now)));

        var published = new List<TagValueChanged>();
        while (!published.Any(m => Equals(m.Value, 2.0)))
        {
            published.AddRange(await _factory.Publisher.NextBatchAsync());
        }

        Assert.DoesNotContain(published, m => m.TagId == invalid.Id);
        Assert.Contains(published, m => m.TagId == valid.Id && Equals(m.Value, 1.0));
    }

    [Theory]
    [InlineData(501, 1)]
    [InlineData(500, 0)]
    [Trait("Requirement", "FDS-OPC-22.7")]
    [Trait("Requirement", "SDS-OPC-186")]
    public async Task Scan_rate_above_500_ms_logs_a_warning_naming_the_tag(int scanRate, int warnings)
    {
        var log = new ListLogger<OpcUaConnection>();
        var monitored = CreateTags(_factory.Create(), logger: log);
        var tag = ValidTag();
        tag.Name = "Slow_Tag";
        tag.ScanRate = scanRate;

        await monitored.AddTagAsync(new RecordingSubscription().Subscription, tag, CancellationToken.None);

        Assert.Equal(warnings, log.Entries.Count(e => e.Level == LogLevel.Warning && e.Message.Contains("Slow_Tag")));
    }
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
    [Trait("Requirement", "FDS-CMP-04.7")]
    [Trait("Requirement", "SDS-CMP-46")]
    [Trait("Requirement", "SDS-CMP-56")]
    public async Task Enumeration_tag_of_a_euromap_device_is_published_as_value_and_name()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (views, attributes) = KindServices(VariableTypeIds.BaseDataVariableType);
        var dataType = new NodeId(3000u, 1);
        attributes.Values[KindNode] = new DataValue(Variant.From(dataType));
        var definition = new EnumDefinition { Fields = new[] { new EnumField { Value = 1, Name = "Production" } } };
        attributes.Values[dataType] = new DataValue(new Variant(new ExtensionObject(definition, false)));
        var monitored = CreateTags(pipeline, namespaceUris: NamespacesWith(0), views: views, attributes: attributes, readValueKinds: true);
        var tag = ValidTag();
        tag.Address = "ns=1;s=Machine.Value";
        tag.DataType = DataType.Json;
        await monitored.AddTagAsync(new RecordingSubscription().Subscription, tag, CancellationToken.None);

        await Notify(monitored, Change(tag, PipelineFactory.Good(new Variant(1), _factory.Now)));

        var published = Assert.Single(await _factory.Publisher.NextBatchAsync());
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse("""{ "value": 1, "name": "Production" }"""),
            Assert.IsType<System.Text.Json.Nodes.JsonObject>(published.Value)));
    }

    [Fact]
    [Trait("Requirement", "SDS-CMP-56")]
    public async Task Without_attribute_services_no_value_kind_is_read_and_the_data_type_conversion_applies()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var views = new FakeViewServices();
        var monitored = CreateTags(pipeline, namespaceUris: NamespacesWith(0), views: views);
        var tag = ValidTag();
        tag.DataType = DataType.Int32;
        await monitored.AddTagAsync(new RecordingSubscription().Subscription, tag, CancellationToken.None);

        await Notify(monitored, Change(tag, PipelineFactory.Good(new Variant(1), _factory.Now)));

        Assert.Equal(1, Assert.Single(await _factory.Publisher.NextBatchAsync()).Value);
        Assert.Empty(views.Browsed);
    }
    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    public async Task Analog_items_of_the_session_follow_its_active_tags()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var (views, attributes) = AnalogServices();
        var monitored = CreateTags(pipeline, namespaceUris: NamespacesWith(0), views: views, attributes: attributes, readValueKinds: true);
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        tag.Address = "ns=1;s=Machine.Value";
        tag.DataType = DataType.Double;

        await monitored.ApplyTagsAsync(subscription.Subscription, [tag], CancellationToken.None);
        Assert.Equal(tag.Id, Assert.Single(monitored.AnalogItems).TagId);

        await monitored.ApplyTagsAsync(subscription.Subscription, [], CancellationToken.None);
        Assert.Empty(monitored.AnalogItems);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.1")]
    [Trait("Requirement", "FDS-CMP-04.2")]
    [Trait("Requirement", "FDS-CMP-04.3")]
    [Trait("Requirement", "SDS-CMP-57")]
    public async Task Failed_value_kind_read_is_logged_at_error_and_the_tag_keeps_the_data_type_conversion()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var log = new ListLogger<OpcUaConnection>();
        var monitored = CreateTags(pipeline, logger: log, namespaceUris: NamespacesWith(0), views: new FakeViewServices(),
            attributes: new FailingAttributeServices(), readValueKinds: true);
        var subscription = new RecordingSubscription();
        var tag = ValidTag();
        tag.DataType = DataType.Int32;

        await monitored.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);
        await Notify(monitored, Change(tag, PipelineFactory.Good(new Variant(7), _factory.Now)));

        Assert.Single(subscription.Added);
        Assert.Equal(1, log.Count(LogLevel.Error));
        Assert.Equal(7, Assert.Single(await _factory.Publisher.NextBatchAsync()).Value);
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

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.3")]
    [Trait("Requirement", "SDS-OPC-114")]
    [Trait("Requirement", "SDS-OPC-371")]
    public async Task Output_tag_add_reads_the_server_data_type_of_its_node()
    {
        var attributes = new FakeAttributeServices();
        attributes.Values[NodeId.Parse("ns=2;s=Level")] = new DataValue(Variant.From(DataTypeIds.Int16));
        var monitored = CreateTags(_factory.Create(), attributes: attributes);
        var output = ValidTag();
        output.TagType = TagType.Output;
        var input = ValidTag();

        await monitored.AddTagAsync(new RecordingSubscription().Subscription, output, CancellationToken.None);
        await monitored.AddTagAsync(new RecordingSubscription().Subscription, input, CancellationToken.None);

        Assert.Equal(BuiltInType.Int16, Assert.Single(monitored.OutputDataTypes, kv => kv.Key == output.Id).Value);
        Assert.Equal(Attributes.DataType, Assert.Single(attributes.Reads).AttributeId);
    }

    private static Tag ScaledTag(Guid id) => new()
    {
        Id = id,
        Name = "T",
        Address = "ns=2;s=Level",
        ScanRate = 250,
        DataType = DataType.Double,
        RawMin = 0,
        RawMax = 10,
        ScaledMin = 0,
        ScaledMax = 100
    };

    public static TheoryData<string, Action<Tag>, int> TagChanges() => new()
    {
        { "Address", t => t.Address = "ns=2;s=Other", 2 },
        { "ScanRate", t => t.ScanRate = 500, 2 },
        { "Deadband", t => t.Deadband = 1, 2 },
        { "DataType", t => t.DataType = DataType.Float, 2 },
        { "TagType", t => t.TagType = TagType.Output, 2 },
        { "RawMin", t => t.RawMin = 1, 2 },
        { "RawMax", t => t.RawMax = 20, 2 },
        { "ScaledMin", t => t.ScaledMin = 5, 2 },
        { "ScaledMax", t => t.ScaledMax = 200, 2 },
        { "Name", t => t.Name = "Renamed", 2 },
        { "Description", t => t.Description = "Not monitored", 1 }
    };

    [Theory]
    [MemberData(nameof(TagChanges))]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "SDS-OPC-33")]
    [Trait("Requirement", "SDS-OPC-374")]
    public async Task Only_a_change_of_a_monitored_property_adds_the_tag_again(string property, Action<Tag> change, int adds)
    {
        var monitored = CreateTags(_factory.Create());
        var subscription = new RecordingSubscription();
        var id = Guid.NewGuid();
        await monitored.ApplyTagsAsync(subscription.Subscription, [ScaledTag(id)], CancellationToken.None);
        var next = ScaledTag(id);
        change(next);

        await monitored.ApplyTagsAsync(subscription.Subscription, [next], CancellationToken.None);

        Assert.Equal(adds, subscription.Added.Count);
        Assert.NotEmpty(property);
    }

    private sealed class FailingAttributeServices : IAttributeServiceSetClientMethods
    {
        public ValueTask<ReadResponse> ReadAsync(RequestHeader? requestHeader, double maxAge, TimestampsToReturn timestampsToReturn,
            ArrayOf<ReadValueId> nodesToRead, CancellationToken ct) => throw new ServiceResultException(StatusCodes.BadCommunicationError);

        public ValueTask<HistoryReadResponse> HistoryReadAsync(RequestHeader? requestHeader, ExtensionObject historyReadDetails,
            TimestampsToReturn timestampsToReturn, bool releaseContinuationPoints, ArrayOf<HistoryReadValueId> nodesToRead,
            CancellationToken ct) => throw new NotSupportedException();

        public ValueTask<WriteResponse> WriteAsync(RequestHeader? requestHeader, ArrayOf<WriteValue> nodesToWrite, CancellationToken ct)
            => throw new NotSupportedException();

        public ValueTask<HistoryUpdateResponse> HistoryUpdateAsync(RequestHeader? requestHeader, ArrayOf<ExtensionObject> historyUpdateDetails,
            CancellationToken ct) => throw new NotSupportedException();
    }
}
