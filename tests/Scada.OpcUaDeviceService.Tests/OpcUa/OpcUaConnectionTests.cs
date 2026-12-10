using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Opc.Ua;
using Opc.Ua.Client.Subscriptions;
using Opc.Ua.Client.Subscriptions.MonitoredItems;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

public sealed class OpcUaConnectionTests : IAsyncDisposable
{
    private readonly PipelineFactory _factory = new();
    private readonly ServiceProvider _services = new ServiceCollection().AddLogging().BuildServiceProvider();
    private TagValuePipeline? _started;

    private OpcUaConnection CreateConnection(TagValuePipeline pipeline)
    {
        var telemetry = new ServiceProviderTelemetryContext(_services);
        var environment = new HostingEnvironment { ContentRootPath = Path.GetTempPath() };
        return new OpcUaConnection(new OpcUaApplicationFactory(environment, telemetry), telemetry, pipeline, _factory.Filter,
            _factory.Time, NullLogger<OpcUaConnection>.Instance);
    }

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

        await _services.DisposeAsync();
    }

    private static DataValueChange Change(Tag tag, DataValue value, Exception? nameFailure = null)
        => new(new FakeMonitoredItem(tag.Id.ToString(), nameFailure), value, null!);

    private ValueTask Notify(OpcUaConnection connection, params DataValueChange[] changes)
        => connection.OnDataChangeNotificationAsync(null!, 1, _factory.Now, changes, default, []);

    private static MonitoredItemOptions ItemOptions(OpcUaSettings? settings)
        => OpcUaConnection.ItemOptions(new MonitoredItemOptions { StartNodeId = NodeId.Parse("ns=2;s=Level") },
            new Tag { ScanRate = 250 }, settings);

    [Fact]
    [Trait("Requirement", "FDS-OPC-10.8")]
    [Trait("Requirement", "FDS-OPC-10.9")]
    [Trait("Requirement", "SDS-OPC-258")]
    [Trait("Requirement", "SDS-OPC-259")]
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
    [Trait("Requirement", "FDS-OPC-22.9")]
    [Trait("Requirement", "SDS-OPC-260")]
    public async Task One_thousand_active_tags_are_all_added_as_monitored_items()
    {
        var connection = CreateConnection(_factory.Create());
        var subscription = new RecordingSubscription();
        var tags = Enumerable.Range(0, 1000).Select(i => new Tag { Id = Guid.NewGuid(), Address = $"ns=2;i={i + 1}", ScanRate = 1000 }).ToList();

        foreach (var tag in tags)
        {
            await connection.AddTagAsync(subscription.Subscription, tag, CancellationToken.None);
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
        var connection = CreateConnection(pipeline);
        var tags = Enumerable.Range(0, 5).Select(_ => PipelineFactory.NewTag()).ToList();
        tags.ForEach(connection.TrackTag);

        for (var round = 0; round < 3; round++)
        {
            var changes = tags.Select(t => Change(t, PipelineFactory.Good(new Variant(round * 10.0), _factory.Now))).ToArray();

            var result = Notify(connection, changes);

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
        var connection = CreateConnection(pipeline);
        var first = PipelineFactory.NewTag();
        var broken = PipelineFactory.NewTag();
        var last = PipelineFactory.NewTag();
        connection.TrackTag(first);
        connection.TrackTag(broken);
        connection.TrackTag(last);

        var result = Notify(connection,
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
    [Trait("Requirement", "SDS-OPC-91")]
    [Trait("Requirement", "SDS-OPC-99")]
    public async Task Notification_value_is_processed_and_published_by_the_value_reader()
    {
        var pipeline = _factory.Create();
        await StartAsync(pipeline);
        var connection = CreateConnection(pipeline);
        var tag = PipelineFactory.NewTag(DataType.Int32);
        connection.TrackTag(tag);

        await Notify(connection, Change(tag, PipelineFactory.Good(new Variant(41.5), _factory.Now)));

        var batch = await _factory.Publisher.NextBatchAsync();
        Assert.Equal(42, Assert.Single(batch).Value);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-17.7")]
    [Trait("Requirement", "FDS-OPC-19.5")]
    [Trait("Requirement", "SDS-OPC-128")]
    [Trait("Requirement", "SDS-OPC-137")]
    [Trait("Requirement", "SDS-OPC-179")]
    public async Task Close_raises_stopped_once_and_dispose_raises_no_state_change()
    {
        var connection = CreateConnection(_factory.Create());
        var states = new List<Scada.Domain.Devices.DeviceState>();
        connection.StateChanged += states.Add;

        await connection.DisposeAsync();
        Assert.Empty(states);

        await connection.CloseAsync(CancellationToken.None);
        Assert.Equal([Scada.Domain.Devices.DeviceState.Stopped], states);
        Assert.False(connection.Completion.IsCompleted);
    }
}
