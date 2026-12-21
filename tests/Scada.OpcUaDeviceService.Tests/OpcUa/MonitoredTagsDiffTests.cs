using Microsoft.Extensions.Logging;
using Opc.Ua;
using Opc.Ua.Client.Subscriptions;
using Opc.Ua.Client.Subscriptions.MonitoredItems;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using static Scada.OpcUaDeviceService.Tests.OpcUa.MonitoredTagsFixtures;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

/// <summary>
/// Adding and applying tags, the change check, and the tag error path of <see cref="MonitoredTags"/>.
/// </summary>
public sealed class MonitoredTagsDiffTests : IAsyncDisposable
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

    private ValueTask Notify(MonitoredTags monitored, params DataValueChange[] changes) => NotifyValues(_factory, monitored, changes);

    private Task<TagValueChanged> NextBadAsync() => NextBad(_factory);

    private static MonitoredItemOptions ItemOptions(OpcUaSettings? settings)
        => MonitoredTags.ItemOptions(new MonitoredItemOptions { StartNodeId = NodeId.Parse("ns=2;s=Level") },
            new Tag { ScanRate = 250 }, settings);

    private int BadCount(Tag tag)
        => _factory.Publisher.PriorityBatches.SelectMany(b => b).Count(m => m.TagId == tag.Id && m.Quality == Quality.Bad);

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
}
