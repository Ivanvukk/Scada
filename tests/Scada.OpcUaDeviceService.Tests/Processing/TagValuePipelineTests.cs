using System.Text.Json;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Processing;

public sealed class TagValuePipelineTests : IAsyncDisposable
{
    private readonly PipelineFactory _factory = new();
    private TagValuePipeline? _started;

    private async Task<TagValuePipeline> StartAsync(TagValuePipeline pipeline)
    {
        await pipeline.StartAsync(CancellationToken.None);
        _started = pipeline;
        return pipeline;
    }

    public async ValueTask DisposeAsync()
    {
        if (_started is not null)
        {
            await _started.StopAsync(CancellationToken.None);
            _started.Dispose();
        }
    }

    private QueuedTagValue? Process(TagValuePipeline pipeline, Tag tag, Variant value)
        => pipeline.Process(tag, PipelineFactory.Good(value, _factory.Now), _factory.Now, _factory.Now);

    private static void Queue(TagValuePipeline pipeline, QueuedTagValue? queued)
    {
        Assert.NotNull(queued);
        Assert.True(pipeline.TryWrite(queued));
    }

    private static Tag ScaledTag(double deadband = 0.0)
    {
        var tag = PipelineFactory.NewTag(DataType.Double, deadband);
        tag.RawMin = 0;
        tag.RawMax = 10;
        tag.ScaledMin = 0;
        tag.ScaledMax = 1000;
        return tag;
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.1")]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-91")]
    public void Deadband_compares_the_unscaled_value_and_the_scaled_value_is_published()
    {
        var pipeline = _factory.Create();
        var tag = ScaledTag(deadband: 1.0);

        var first = Process(pipeline, tag, new Variant(5.0));
        var second = Process(pipeline, tag, new Variant(5.5));

        Assert.Equal(500.0, first?.Message.Value);
        Assert.Null(second);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.3")]
    [Trait("Requirement", "FDS-OPC-14.1")]
    [Trait("Requirement", "SDS-OPC-91")]
    public void Conversion_runs_before_change_filtering()
    {
        var pipeline = _factory.Create();
        var tag = PipelineFactory.NewTag(DataType.Int32);

        var first = Process(pipeline, tag, new Variant(2.4));
        var second = Process(pipeline, tag, new Variant(2.2));

        Assert.Equal(2, first?.Message.Value);
        Assert.Null(second);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.2")]
    [Trait("Requirement", "FDS-OPC-14.7")]
    [Trait("Requirement", "SDS-OPC-90")]
    [Trait("Requirement", "SDS-OPC-218")]
    public void Conversion_failure_publishes_bad_with_no_value_and_the_value_timestamp()
    {
        var pipeline = _factory.Create();
        var tag = PipelineFactory.NewTag(DataType.Int16);
        var sourceTimestamp = new DateTime(2026, 12, 10, 7, 59, 58, DateTimeKind.Utc);

        var queued = pipeline.Process(tag, PipelineFactory.Good(new Variant(70000.0), sourceTimestamp), _factory.Now, _factory.Now);

        Assert.NotNull(queued);
        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, sourceTimestamp), queued.Message);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.3")]
    [Trait("Requirement", "SDS-OPC-98")]
    public void Publish_time_fallback_is_stated_in_utc()
    {
        var pipeline = _factory.Create();
        var tag = PipelineFactory.NewTag();
        var publishTime = new DateTime(2026, 12, 10, 7, 0, 0, DateTimeKind.Unspecified);

        var queued = pipeline.Process(tag, new DataValue(new Variant(1.0), StatusCodes.Good), publishTime, _factory.Now);

        Assert.NotNull(queued);
        Assert.Equal(DateTimeKind.Utc, queued.Message.Timestamp.Kind);
        Assert.Equal(publishTime.Ticks, queued.Message.Timestamp.Ticks);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.3")]
    [Trait("Requirement", "SDS-OPC-98")]
    public async Task Bad_timestamp_given_in_local_time_is_published_in_utc()
    {
        var pipeline = await StartAsync(_factory.Create());
        var tag = PipelineFactory.NewTag();
        var local = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Local);

        _ = pipeline.PublishAllBadAsync([tag], local);

        var batch = await _factory.Publisher.NextBatchAsync();
        Assert.Equal(DateTimeKind.Utc, batch[0].Timestamp.Kind);
        Assert.Equal(local.ToUniversalTime(), batch[0].Timestamp);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.1")]
    [Trait("Requirement", "FDS-OPC-15.4")]
    [Trait("Requirement", "FDS-OPC-22.8")]
    [Trait("Requirement", "SDS-OPC-99")]
    [Trait("Requirement", "SDS-OPC-101")]
    public async Task Value_reader_publishes_queued_values_in_batches_of_at_most_max_batch_size()
    {
        var pipeline = _factory.Create(maxBatchSize: 3);
        var tags = Enumerable.Range(0, 7).Select(_ => PipelineFactory.NewTag()).ToList();
        foreach (var tag in tags)
        {
            Queue(pipeline, Process(pipeline, tag, new Variant(1.0)));
        }

        await StartAsync(pipeline);

        var sizes = new[]
        {
            (await _factory.Publisher.NextBatchAsync()).Length,
            (await _factory.Publisher.NextBatchAsync()).Length,
            (await _factory.Publisher.NextBatchAsync()).Length
        };
        Assert.Equal([3, 3, 1], sizes);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.4")]
    [Trait("Requirement", "FDS-OPC-15.9")]
    [Trait("Requirement", "SDS-OPC-199")]
    [Trait("Requirement", "SDS-OPC-226")]
    public void Value_channel_accepts_writes_while_nothing_reads_it()
    {
        var pipeline = _factory.Create(queueCapacity: 2);
        var tag = PipelineFactory.NewTag();

        for (var i = 0; i < 5; i++)
        {
            Assert.True(pipeline.TryWrite(new QueuedTagValue(new TagValueChanged(tag.Id, i, Quality.Good, _factory.Now), _factory.Now)));
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.13")]
    [Trait("Requirement", "FDS-OPC-15.9")]
    [Trait("Requirement", "SDS-OPC-331")]
    public void Value_queue_holds_100000_values_and_discards_beyond_that()
    {
        var pipeline = _factory.Create();
        var tag = PipelineFactory.NewTag();

        for (var i = 0; i <= 100_000; i++)
        {
            Assert.True(pipeline.TryWrite(new QueuedTagValue(new TagValueChanged(tag.Id, i, Quality.Good, _factory.Now), _factory.Now)));
            if (i == 99_999)
            {
                Assert.Empty(Warnings());
            }
        }

        Assert.Equal(100_000, TagValuePipeline.ValueQueueCapacity);
        Assert.Equal(100_000, pipeline.QueuedCount);
        Assert.Single(Warnings());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.13")]
    [Trait("Requirement", "SDS-OPC-332")]
    public void Test_capacity_override_replaces_the_value_queue_capacity()
    {
        var pipeline = _factory.Create(queueCapacity: 3);
        var tag = PipelineFactory.NewTag();

        for (var i = 0; i < 5; i++)
        {
            Assert.True(pipeline.TryWrite(new QueuedTagValue(new TagValueChanged(tag.Id, i, Quality.Good, _factory.Now), _factory.Now)));
        }

        Assert.Equal(3, pipeline.QueuedCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-103")]
    [Trait("Requirement", "SDS-OPC-104")]
    public async Task Broker_available_republishes_the_scaled_current_value_of_every_tag_without_filtering()
    {
        var pipeline = await StartAsync(_factory.Create());
        var scaled = ScaledTag(deadband: 100.0);
        var text = PipelineFactory.NewTag(DataType.String);
        Queue(pipeline, Process(pipeline, scaled, new Variant(5.0)));
        Queue(pipeline, Process(pipeline, text, new Variant("on")));
        Assert.Null(Process(pipeline, scaled, new Variant(5.5)));
        await DrainAsync(2);

        _factory.Publisher.RaiseBrokerAvailable();

        var republished = await DrainAsync(2);
        Assert.Contains(republished, m => m.TagId == scaled.Id && Equals(m.Value, 550.0) && m.Quality == Quality.Good);
        Assert.Contains(republished, m => m.TagId == text.Id && Equals(m.Value, "on"));
        // The filter still holds 5.0 as last published value: the republish did not record 5.5.
        Assert.Null(Process(pipeline, scaled, new Variant(5.5)));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-104")]
    public async Task Current_value_after_a_bad_publication_is_bad()
    {
        var pipeline = await StartAsync(_factory.Create());
        var tag = PipelineFactory.NewTag();
        Queue(pipeline, Process(pipeline, tag, new Variant(1.0)));
        await DrainAsync(1);
        await pipeline.PublishAllBadAsync([tag], _factory.Now).WaitAsync(TimeSpan.FromSeconds(5));
        await DrainAsync(1);
        _factory.Time.Advance(TimeSpan.FromSeconds(1));

        _factory.Publisher.RaiseBrokerAvailable();

        var republished = await DrainAsync(1);
        Assert.Equal(Quality.Bad, republished[0].Quality);
        Assert.Null(republished[0].Value);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-162")]
    public async Task Bad_publication_completes_on_broker_confirmation()
    {
        var release = new TaskCompletionSource();
        _factory.Publisher.Gate = _ => release.Task;
        var pipeline = await StartAsync(_factory.Create());
        var tags = new[] { PipelineFactory.NewTag(), PipelineFactory.NewTag() };

        var completion = pipeline.PublishAllBadAsync(tags, _factory.Now);

        var batch = await _factory.Publisher.NextBatchAsync();
        Assert.All(batch, m => Assert.Equal((Quality.Bad, (object?)null), (m.Quality, m.Value)));
        Assert.Equal(tags.Select(t => t.Id).Order(), batch.Select(m => m.TagId).Order());
        Assert.False(completion.IsCompleted);

        release.SetResult();

        await completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-162")]
    [Trait("Requirement", "SDS-OPC-251")]
    public async Task Bad_publication_does_not_complete_when_a_message_is_not_confirmed()
    {
        var failing = PipelineFactory.NewTag();
        _factory.Publisher.Confirmed = batch => batch.Count(m => m.TagId != failing.Id);
        var pipeline = await StartAsync(_factory.Create());

        var first = pipeline.PublishAllBadAsync([failing], _factory.Now);
        var second = pipeline.PublishAllBadAsync([PipelineFactory.NewTag()], _factory.Now);

        await second.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(first.IsCompleted);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-162")]
    public async Task Bad_publication_is_not_queued_behind_values_waiting_for_the_broker()
    {
        _factory.Publisher.Gate = batch => batch.Any(m => m.Quality == Quality.Good) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var pipeline = await StartAsync(_factory.Create(maxBatchSize: 2));
        var tags = Enumerable.Range(0, 10).Select(_ => PipelineFactory.NewTag()).ToList();
        foreach (var tag in tags)
        {
            Queue(pipeline, Process(pipeline, tag, new Variant(1.0)));
        }

        await pipeline.PublishAllBadAsync(tags, _factory.Now).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-182")]
    public async Task Value_received_before_the_latest_bad_publication_of_its_tag_is_dropped()
    {
        var pipeline = _factory.Create();
        var tag = PipelineFactory.NewTag();
        var other = PipelineFactory.NewTag();
        Queue(pipeline, Process(pipeline, tag, new Variant(1.0)));
        Queue(pipeline, Process(pipeline, other, new Variant(1.0)));
        _factory.Time.Advance(TimeSpan.FromSeconds(1));
        _ = pipeline.PublishAllBadAsync([tag], _factory.Now);
        _factory.Time.Advance(TimeSpan.FromSeconds(1));
        Queue(pipeline, Process(pipeline, tag, new Variant(2.0)));

        await StartAsync(pipeline);

        var published = await DrainAsync(3);
        var values = published.Where(m => m.Quality == Quality.Good).ToList();
        Assert.Equal(2, values.Count);
        Assert.Contains(values, m => m.TagId == tag.Id && Equals(m.Value, 2.0));
        Assert.Contains(values, m => m.TagId == other.Id && Equals(m.Value, 1.0));
        Assert.DoesNotContain(values, m => m.TagId == tag.Id && Equals(m.Value, 1.0));
    }

    private List<string> Warnings()
        => _factory.Logger.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message).ToList();

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.9")]
    [Trait("Requirement", "FDS-OPC-15.10")]
    [Trait("Requirement", "FDS-OPC-15.11")]
    [Trait("Requirement", "FDS-OPC-15.12")]
    [Trait("Requirement", "SDS-OPC-226")]
    [Trait("Requirement", "SDS-OPC-227")]
    [Trait("Requirement", "SDS-OPC-228")]
    [Trait("Requirement", "SDS-OPC-229")]
    [Trait("Requirement", "SDS-OPC-230")]
    [Trait("Requirement", "SDS-OPC-231")]
    [Trait("Requirement", "SDS-OPC-233")]
    public async Task Overflow_episode_logs_one_warning_at_start_none_during_and_the_count_at_the_end()
    {
        var release = new TaskCompletionSource();
        _factory.Publisher.Gate = _ => release.Task;
        var pipeline = _factory.Create(queueCapacity: 2);
        pipeline.DeviceName = "PLC_7";
        var tags = Enumerable.Range(0, 5).Select(_ => PipelineFactory.NewTag()).ToList();

        Queue(pipeline, Process(pipeline, tags[0], new Variant(1.0)));
        Queue(pipeline, Process(pipeline, tags[1], new Variant(1.0)));
        Assert.Empty(Warnings());

        Queue(pipeline, Process(pipeline, tags[2], new Variant(1.0)));
        Assert.Single(Warnings());
        Assert.Contains("PLC_7", Warnings()[0]);

        Queue(pipeline, Process(pipeline, tags[3], new Variant(1.0)));
        Queue(pipeline, Process(pipeline, tags[3], new Variant(2.0)));
        Assert.Single(Warnings());

        // The reader takes the two newest values and blocks on the broker, which empties the channel.
        await StartAsync(pipeline);
        var held = await _factory.Publisher.NextBatchAsync();
        Assert.Equal([tags[3].Id, tags[3].Id], held.Select(m => m.TagId));

        Queue(pipeline, Process(pipeline, tags[4], new Variant(1.0)));

        var warnings = Warnings();
        Assert.Equal(2, warnings.Count);
        Assert.Contains("PLC_7", warnings[1]);
        Assert.Contains(" 3 ", warnings[1]);
        // The gate stays closed: with more tags than capacity, every republish would overflow again (SDS-OPC-330).
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.9")]
    [Trait("Requirement", "SDS-OPC-232")]
    [Trait("Requirement", "SDS-OPC-234")]
    [Trait("Requirement", "SDS-OPC-235")]
    public async Task After_an_overflow_episode_every_current_value_is_republished_once_the_channel_drained()
    {
        var release = new TaskCompletionSource();
        _factory.Publisher.Gate = _ => release.Task;
        var pipeline = _factory.Create(queueCapacity: 3);
        var tags = Enumerable.Range(0, 3).Select(_ => PipelineFactory.NewTag()).ToList();
        Queue(pipeline, Process(pipeline, tags[0], new Variant(0.0)));
        Queue(pipeline, Process(pipeline, tags[1], new Variant(0.0)));
        Queue(pipeline, Process(pipeline, tags[2], new Variant(0.0)));
        Queue(pipeline, Process(pipeline, tags[2], new Variant(1.0)));
        Queue(pipeline, Process(pipeline, tags[2], new Variant(2.0)));

        await StartAsync(pipeline);
        await _factory.Publisher.NextBatchAsync();
        Queue(pipeline, Process(pipeline, tags[0], new Variant(5.0)));
        release.SetResult();

        var after = await DrainAsync(4);
        Assert.Equal((tags[0].Id, (object?)5.0), (after[0].TagId, after[0].Value));
        var republished = after.Skip(1).ToList();
        Assert.Equal(tags.Select(t => t.Id).Order(), republished.Select(m => m.TagId).Order());
        // The only value of tags[1] was discarded in the episode, so the republish restores it.
        Assert.Contains(republished, m => m.TagId == tags[1].Id && Equals(m.Value, 0.0));
        Assert.False(_factory.Publisher.TryGetBatch(out _));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.9")]
    [Trait("Requirement", "SDS-OPC-237")]
    [Trait("Requirement", "SDS-OPC-238")]
    public void Nothing_is_queued_before_the_broker_is_first_available()
    {
        var pipeline = _factory.Create(brokerAvailable: false);
        var queued = Process(pipeline, PipelineFactory.NewTag(), new Variant(1.0));

        Assert.NotNull(queued);
        Assert.False(pipeline.TryWrite(queued));
        Assert.Equal(0, pipeline.QueuedCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "FDS-OPC-15.9")]
    [Trait("Requirement", "SDS-OPC-237")]
    [Trait("Requirement", "SDS-OPC-238")]
    [Trait("Requirement", "SDS-OPC-239")]
    [Trait("Requirement", "SDS-OPC-240")]
    public async Task Broker_outage_empties_the_queue_without_an_overflow_episode_and_republishes_on_return()
    {
        var pipeline = _factory.Create(queueCapacity: 2);
        var tag = PipelineFactory.NewTag();
        var other = PipelineFactory.NewTag();
        Queue(pipeline, Process(pipeline, tag, new Variant(1.0)));
        Queue(pipeline, Process(pipeline, other, new Variant(1.0)));

        _factory.Publisher.RaiseBrokerUnavailable();
        var duringOutage = Process(pipeline, tag, new Variant(2.0));
        Assert.NotNull(duringOutage);
        Assert.False(pipeline.TryWrite(duringOutage));

        await StartAsync(pipeline);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (pipeline.QueuedCount > 0 && DateTime.UtcNow < deadline)
        {
            await Task.Yield();
        }

        Assert.Equal(0, pipeline.QueuedCount);
        Assert.False(_factory.Publisher.TryGetBatch(out _));
        Assert.Empty(Warnings());

        _factory.Publisher.RaiseBrokerAvailable();

        var republished = await DrainAsync(2);
        Assert.Contains(republished, m => m.TagId == tag.Id && Equals(m.Value, 2.0));
        Assert.Contains(republished, m => m.TagId == other.Id && Equals(m.Value, 1.0));
        Assert.DoesNotContain(republished, m => m.TagId == tag.Id && Equals(m.Value, 1.0));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.3")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-183")]
    public async Task Bad_publication_is_recorded_and_skips_tags_already_bad_without_value()
    {
        var pipeline = await StartAsync(_factory.Create());
        var tag = PipelineFactory.NewTag();
        Queue(pipeline, Process(pipeline, tag, new Variant(1.0)));
        await DrainAsync(1);

        await pipeline.PublishAllBadAsync([tag], _factory.Now).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(Quality.Bad, (await DrainAsync(1))[0].Quality);

        var again = pipeline.PublishAllBadAsync([tag], _factory.Now);

        Assert.True(again.IsCompletedSuccessfully);
        Assert.False(_factory.Filter.ShouldSend(tag, null, Quality.Bad));
        Assert.False(_factory.Publisher.TryGetBatch(out _));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.17")]
    [Trait("Requirement", "FDS-OPC-14.22")]
    [Trait("Requirement", "SDS-OPC-319")]
    [Trait("Requirement", "SDS-OPC-325")]
    public void Array_value_is_published_good_as_a_json_array_in_the_message_body()
    {
        var pipeline = _factory.Create();

        var array = Process(pipeline, PipelineFactory.NewTag(DataType.Json), new Variant(new ArrayOf<double>(new[] { 1.0, 2.5 })));

        Assert.Equal(Quality.Good, array!.Message.Quality);
        using var body = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(array.Message, MessageSerializer.Options));
        Assert.Equal("[1,2.5]", body.RootElement.GetProperty("value").GetRawText());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.23")]
    [Trait("Requirement", "SDS-OPC-326")]
    [Trait("Requirement", "SDS-OPC-90")]
    public void Array_or_structure_value_of_a_tag_with_ranges_is_published_bad_with_no_value()
    {
        var pipeline = _factory.Create();
        var tag = PipelineFactory.NewTag(DataType.Json);
        tag.RawMin = 0;
        tag.RawMax = 100;
        tag.ScaledMin = 0;
        tag.ScaledMax = 10;

        var array = Process(pipeline, tag, new Variant(new ArrayOf<double>(new[] { 1.0, 2.0 })));
        var structure = Process(pipeline, PipelineFactory.NewTag(DataType.Json), new Variant(new ExtensionObject()));

        Assert.Equal((Quality.Bad, (object?)null), (array!.Message.Quality, array.Message.Value));
        Assert.Equal((Quality.Bad, (object?)null), (structure!.Message.Quality, structure.Message.Value));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-13.3")]
    [Trait("Requirement", "FDS-OPC-13.5")]
    [Trait("Requirement", "SDS-OPC-83")]
    [Trait("Requirement", "SDS-OPC-327")]
    public void Unchanged_array_is_not_published_again_and_a_changed_element_is()
    {
        var pipeline = _factory.Create();
        var tag = PipelineFactory.NewTag(DataType.Json);

        var first = Process(pipeline, tag, new Variant(new ArrayOf<double>(new[] { 1.0, 2.0 })));
        var same = Process(pipeline, tag, new Variant(new ArrayOf<double>(new[] { 1.0, 2.0 })));
        var changed = Process(pipeline, tag, new Variant(new ArrayOf<double>(new[] { 1.0, 2.5 })));

        Assert.NotNull(first);
        Assert.Null(same);
        Assert.NotNull(changed);
    }

    [Theory]
    [InlineData(double.NaN, DataType.Boolean)]
    [InlineData(double.PositiveInfinity, DataType.Float)]
    [InlineData(double.NegativeInfinity, DataType.String)]
    [Trait("Requirement", "FDS-OPC-14.9")]
    [Trait("Requirement", "SDS-OPC-90")]
    [Trait("Requirement", "SDS-OPC-241")]
    public void Non_finite_value_is_published_bad_with_no_value(double source, DataType dataType)
    {
        var pipeline = _factory.Create();

        var queued = Process(pipeline, PipelineFactory.NewTag(dataType), new Variant(source));

        Assert.NotNull(queued);
        Assert.Equal((Quality.Bad, (object?)null), (queued.Message.Quality, queued.Message.Value));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.9")]
    [Trait("Requirement", "SDS-OPC-90")]
    [Trait("Requirement", "SDS-OPC-242")]
    public void Infinity_text_for_a_float_tag_is_published_bad_with_no_value()
    {
        var pipeline = _factory.Create();

        var queued = Process(pipeline, PipelineFactory.NewTag(DataType.Float), new Variant("Infinity"));

        Assert.NotNull(queued);
        Assert.Equal((Quality.Bad, (object?)null), (queued.Message.Quality, queued.Message.Value));
    }

    private async Task<List<TagValueChanged>> DrainAsync(int count)
    {
        var messages = new List<TagValueChanged>();
        while (messages.Count < count)
        {
            messages.AddRange(await _factory.Publisher.NextBatchAsync());
        }

        Assert.Equal(count, messages.Count);
        return messages;
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.12")]
    [Trait("Requirement", "SDS-OPC-230")]
    public async Task Overflow_episode_ends_only_once_the_channel_holds_at_most_half_its_capacity()
    {
        var release = new TaskCompletionSource();
        _factory.Publisher.Gate = _ => release.Task;
        var pipeline = _factory.Create(queueCapacity: 4, maxBatchSize: 1);
        var tags = Enumerable.Range(0, 8).Select(_ => PipelineFactory.NewTag()).ToList();
        for (var i = 0; i < 5; i++)
        {
            Queue(pipeline, Process(pipeline, tags[i], new Variant(1.0)));
        }

        Assert.Single(Warnings());

        // The reader takes one value and blocks: 3 queued, then a write makes 4 of 4 (no drop, above 50 %).
        await StartAsync(pipeline);
        await _factory.Publisher.NextBatchAsync();
        Assert.False(pipeline.EndsOverflowEpisode());
        Queue(pipeline, Process(pipeline, tags[5], new Variant(1.0)));
        Assert.Single(Warnings());
        // The gate stays closed: with more tags than capacity, every republish would overflow again (SDS-OPC-330).
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.12")]
    [Trait("Requirement", "SDS-OPC-330")]
    [Trait("Requirement", "SDS-OPC-231")]
    [Trait("Requirement", "SDS-OPC-234")]
    public async Task Overflow_episode_ends_without_a_new_write_once_the_reader_drains_to_half()
    {
        var release = new TaskCompletionSource();
        _factory.Publisher.Gate = _ => release.Task;
        var pipeline = _factory.Create(queueCapacity: 4, maxBatchSize: 2);
        pipeline.DeviceName = "PLC_7";
        var tags = Enumerable.Range(0, 2).Select(_ => PipelineFactory.NewTag()).ToList();
        for (var i = 0; i < 6; i++)
        {
            Queue(pipeline, Process(pipeline, tags[i % 2], new Variant((double)i)));
        }

        Assert.Single(Warnings());

        // The reader takes 2 of 4 values, which leaves the channel at 50 % with no write after it.
        await StartAsync(pipeline);
        await _factory.Publisher.NextBatchAsync();
        var warnings = Warnings();
        Assert.Equal(2, warnings.Count);
        Assert.Contains("PLC_7", warnings[1]);
        Assert.Contains(" 2 ", warnings[1]);

        // The next read and the republish of both current values log no second end Warning.
        release.SetResult();
        await DrainAsync(4);
        Assert.Equal(2, Warnings().Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.12")]
    [Trait("Requirement", "SDS-OPC-330")]
    [Trait("Requirement", "SDS-OPC-231")]
    [Trait("Requirement", "SDS-OPC-230")]
    public async Task Write_after_the_reader_ended_the_episode_logs_no_second_end_warning()
    {
        var release = new TaskCompletionSource();
        _factory.Publisher.Gate = _ => release.Task;
        var pipeline = _factory.Create(queueCapacity: 4, maxBatchSize: 4);
        var tags = Enumerable.Range(0, 2).Select(_ => PipelineFactory.NewTag()).ToList();
        for (var i = 0; i < 5; i++)
        {
            Queue(pipeline, Process(pipeline, tags[i % 2], new Variant((double)i)));
        }

        await StartAsync(pipeline);
        await _factory.Publisher.NextBatchAsync();
        Assert.Equal(2, Warnings().Count);

        Queue(pipeline, Process(pipeline, tags[0], new Variant(10.0)));
        Assert.Equal(2, Warnings().Count);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.12")]
    [Trait("Requirement", "SDS-OPC-330")]
    [Trait("Requirement", "SDS-OPC-231")]
    [Trait("Requirement", "SDS-OPC-239")]
    public async Task Broker_down_drain_ends_a_running_overflow_episode()
    {
        var pipeline = _factory.Create(queueCapacity: 2);
        var tag = PipelineFactory.NewTag();
        for (var i = 0; i < 3; i++)
        {
            Queue(pipeline, Process(pipeline, tag, new Variant((double)i)));
        }

        Assert.Single(Warnings());
        _factory.Publisher.RaiseBrokerUnavailable();

        await StartAsync(pipeline);
        // The first awaited Warning is the episode start logged above, the second the episode end of the drain.
        await _factory.Logger.NextAsync(LogLevel.Warning);
        await _factory.Logger.NextAsync(LogLevel.Warning);

        var warnings = Warnings();
        Assert.Equal(2, warnings.Count);
        Assert.Contains(" 1 ", warnings[1]);
        Assert.Equal(0, pipeline.QueuedCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.12")]
    [Trait("Requirement", "SDS-OPC-230")]
    public void Episode_end_test_reports_true_at_50_percent_and_false_above()
    {
        var pipeline = _factory.Create(queueCapacity: 4);
        var tags = Enumerable.Range(0, 3).Select(_ => PipelineFactory.NewTag()).ToList();

        Queue(pipeline, Process(pipeline, tags[0], new Variant(1.0)));
        Queue(pipeline, Process(pipeline, tags[1], new Variant(1.0)));
        Assert.True(pipeline.EndsOverflowEpisode());

        Queue(pipeline, Process(pipeline, tags[2], new Variant(1.0)));
        Assert.False(pipeline.EndsOverflowEpisode());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.10")]
    [Trait("Requirement", "SDS-OPC-255")]
    public void Non_finite_scaled_value_is_published_bad_with_no_value()
    {
        var pipeline = _factory.Create();
        var tag = ScaledTag();
        tag.ScaledMax = double.MaxValue;
        tag.ScaledMin = -double.MaxValue;

        var queued = Process(pipeline, tag, new Variant(10.0));

        Assert.NotNull(queued);
        Assert.Null(queued.Message.Value);
        Assert.Equal(Quality.Bad, queued.Message.Quality);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-05.2")]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-254")]
    public async Task Removed_tags_are_not_republished_when_the_broker_becomes_available()
    {
        var pipeline = await StartAsync(_factory.Create());
        var kept = PipelineFactory.NewTag();
        var removed = PipelineFactory.NewTag();
        Process(pipeline, kept, new Variant(1.0));
        Process(pipeline, removed, new Variant(1.0));

        pipeline.RemoveTags([removed.Id]);
        _factory.Publisher.RaiseBrokerAvailable();

        var republished = await _factory.Publisher.NextBatchAsync();
        Assert.Equal([kept.Id], republished.Select(m => m.TagId));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.6")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-181")]
    public async Task Bad_publication_uses_the_priority_path_while_a_value_batch_waits_for_the_broker()
    {
        _factory.Publisher.Gate = batch => batch.Any(m => m.Quality == Quality.Good) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var pipeline = await StartAsync(_factory.Create(maxBatchSize: 1));
        var tag = PipelineFactory.NewTag();
        Queue(pipeline, Process(pipeline, tag, new Variant(1.0)));
        await _factory.Publisher.NextBatchAsync();

        await pipeline.PublishAllBadAsync([tag], _factory.Now).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Single(_factory.Publisher.PriorityBatches);
        Assert.Equal(1, _factory.Publisher.ValueBatchCount);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-11.1")]
    [Trait("Requirement", "FDS-OPC-11.4")]
    [Trait("Requirement", "FDS-OPC-11.6")]
    [Trait("Requirement", "SDS-OPC-74")]
    public async Task Tag_error_publishes_bad_with_no_value_and_the_detection_time()
    {
        var pipeline = await StartAsync(_factory.Create());
        var tag = PipelineFactory.NewTag();

        var confirmed = pipeline.PublishTagErrorAsync(tag);

        Assert.Equal(new TagValueChanged(tag.Id, null, Quality.Bad, _factory.Now), Assert.Single(await _factory.Publisher.NextBatchAsync()));
        await confirmed.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "SDS-OPC-81")]
    public async Task Every_bad_message_carries_the_timestamp_passed_to_publish_all_bad()
    {
        var pipeline = await StartAsync(_factory.Create());
        var tags = new[] { PipelineFactory.NewTag(), PipelineFactory.NewTag() };
        var lastContact = new DateTime(2026, 12, 10, 7, 59, 58, DateTimeKind.Utc);

        await pipeline.PublishAllBadAsync(tags, lastContact).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.All(_factory.Publisher.PriorityBatches.SelectMany(b => b), m => Assert.Equal(lastContact, m.Timestamp));
        Assert.Equal(2, _factory.Publisher.PriorityBatches.SelectMany(b => b).Count());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-21.2")]
    [Trait("Requirement", "FDS-OPC-21.3")]
    [Trait("Requirement", "SDS-OPC-149")]
    [Trait("Requirement", "SDS-OPC-150")]
    public async Task Confirmed_values_are_counted_and_their_latency_from_receipt_is_recorded()
    {
        using var recorder = new MetricRecorder(_factory.MeterFactory);
        var pipeline = await StartAsync(_factory.Create());
        var tag = PipelineFactory.NewTag();
        var queued = pipeline.Process(tag, PipelineFactory.Good(new Variant(1.0), _factory.Now), _factory.Now, _factory.Now.AddMilliseconds(-30));

        Queue(pipeline, queued);
        await _factory.Publisher.NextBatchAsync();
        await pipeline.PublishAllBadAsync([PipelineFactory.NewTag()], _factory.Now).WaitAsync(TimeSpan.FromSeconds(5));

        await recorder.WaitUntilAsync(() => recorder.Values(OpcUaDeviceMetrics.ValuesPublishedName).Sum() == 2
            && recorder.Values(OpcUaDeviceMetrics.PublishLatencyName).Any());
        Assert.Equal([30.0], recorder.Values(OpcUaDeviceMetrics.PublishLatencyName));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-21.3")]
    [Trait("Requirement", "SDS-OPC-150")]
    public async Task Partly_confirmed_batch_records_no_latency()
    {
        using var recorder = new MetricRecorder(_factory.MeterFactory);
        _factory.Publisher.Confirmed = batch => batch.Length == 2 ? 1 : batch.Length;
        var pipeline = _factory.Create();
        var receivedAt = _factory.Now.AddMilliseconds(-30);
        // Queued before the readers start, so both values form one batch.
        Queue(pipeline, pipeline.Process(PipelineFactory.NewTag(), PipelineFactory.Good(new Variant(1.0), _factory.Now), _factory.Now, receivedAt));
        Queue(pipeline, pipeline.Process(PipelineFactory.NewTag(), PipelineFactory.Good(new Variant(1.0), _factory.Now), _factory.Now, receivedAt));
        await StartAsync(pipeline);
        Assert.Equal(2, (await _factory.Publisher.NextBatchAsync()).Length);

        // A later, fully confirmed batch is published only after the first batch was recorded.
        Queue(pipeline, pipeline.Process(PipelineFactory.NewTag(), PipelineFactory.Good(new Variant(1.0), _factory.Now), _factory.Now, receivedAt));
        await recorder.WaitUntilAsync(() => recorder.Values(OpcUaDeviceMetrics.PublishLatencyName).Any());

        Assert.Equal([1.0, 1.0], recorder.Values(OpcUaDeviceMetrics.ValuesPublishedName));
        Assert.Equal([30.0], recorder.Values(OpcUaDeviceMetrics.PublishLatencyName));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.2")]
    [Trait("Requirement", "FDS-OPC-20.8")]
    [Trait("Requirement", "SDS-OPC-278")]
    public void Device_name_of_the_pipeline_reaches_the_publisher()
    {
        var pipeline = _factory.Create();

        pipeline.DeviceName = "PLC_7";

        Assert.Equal("PLC_7", _factory.Publisher.DeviceName);
    }

    [Fact]
    [Trait("Category", "Performance")]
    [Trait("Requirement", "FDS-OPC-12.6")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    [Trait("Requirement", "SDS-OPC-180")]
    public async Task Bad_publication_of_1000_tags_is_confirmed_within_800_ms()
    {
        var pipeline = await StartAsync(_factory.Create());
        var tags = Enumerable.Range(0, 1000).Select(_ => PipelineFactory.NewTag()).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await pipeline.PublishAllBadAsync(tags, _factory.Now).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(800), $"Bad publication took {watch.Elapsed.TotalMilliseconds} ms");
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.24")]
    [Trait("Requirement", "SDS-OPC-346")]
    [Trait("Requirement", "SDS-OPC-347")]
    [Trait("Requirement", "SDS-OPC-348")]
    [Trait("Requirement", "SDS-OPC-363")]
    public void Unconvertible_structure_logs_one_warning_naming_the_tag_the_first_time_per_tag()
    {
        var pipeline = _factory.Create();
        pipeline.DeviceName = "Boiler";
        var tag = PipelineFactory.NewTag(DataType.Json);
        tag.Name = "Status";
        var other = PipelineFactory.NewTag(DataType.Json);
        var unconvertible = new Variant(new ExtensionObject());

        var first = Process(pipeline, tag, unconvertible);
        Process(pipeline, tag, unconvertible);
        Process(pipeline, tag, new Variant(new ArrayOf<ExtensionObject>(new[] { new ExtensionObject() })));

        Assert.NotNull(first);
        Assert.Equal(Quality.Bad, first.Message.Quality);
        var warning = Assert.Single(_factory.Logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("Boiler", warning.Message);
        Assert.Contains("Status", warning.Message);
        Assert.Contains(tag.Id.ToString(), warning.Message);

        Process(pipeline, other, unconvertible);
        Assert.Equal(2, _factory.Logger.Count(LogLevel.Warning));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-14.24")]
    [Trait("Requirement", "SDS-OPC-347")]
    [Trait("Requirement", "SDS-OPC-363")]
    public void Conversion_failure_without_a_structure_logs_no_structure_warning()
    {
        var pipeline = _factory.Create();
        var tag = PipelineFactory.NewTag(DataType.Double);

        var queued = Process(pipeline, tag, new Variant(double.NaN));

        Assert.NotNull(queued);
        Assert.Equal(Quality.Bad, queued.Message.Quality);
        Assert.Equal(0, _factory.Logger.Count(LogLevel.Warning));
    }
}
