using Microsoft.Extensions.Logging;
using Opc.Ua;
using Opc.Ua.Client.Subscriptions;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using static Scada.OpcUaDeviceService.Tests.Fakes.NodeFixtures;
using static Scada.OpcUaDeviceService.Tests.OpcUa.MonitoredTagsFixtures;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

/// <summary>
/// Value processing, output data types, value kinds, and analog items of <see cref="MonitoredTags"/>.
/// </summary>
public sealed class MonitoredTagsValueKindTests : IAsyncDisposable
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
