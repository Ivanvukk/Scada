using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Processing;

/// <summary>
/// Turns server values into value-changed messages and publishes them.
/// The notification callback converts, filters and scales each value (CPU only) and queues it.
/// A value reader and a Bad reader publish the queued messages to the broker.
/// </summary>
public sealed class TagValuePipeline : BackgroundService
{
    private readonly ITagValuePublisher _publisher;
    private readonly DeadbandFilter _deadbandFilter;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TagValuePipeline> _logger;
    private readonly OpcUaDeviceMetrics _metrics;
    private readonly int _maxBatchSize;
    private readonly int _queueCapacity;
    private readonly Channel<QueuedTagValue> _values;
    private readonly Channel<BadItem> _priority;
    private readonly ConcurrentDictionary<Guid, CurrentValue> _current = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _lastBadPublishedAt = new();
    // SDS-OPC-346 — Tag ids already warned about an unconvertible structure
    private readonly ConcurrentDictionary<Guid, bool> _structureWarned = new();
    private volatile string _deviceName = string.Empty;
    private long _totalDropped;
    private long _episodeDropped;
    private int _republishPending;
    // SDS-OPC-237 — Broker-down flag set from construction
    private int _brokerDown = 1;

    /// <summary>
    /// Capacity of the value channel in queued values.
    /// </summary>
    // SDS-OPC-331 — Fixed value channel capacity of 100,000
    internal const int ValueQueueCapacity = 100_000;

    /// <summary>
    /// Creates the pipeline and its value and priority channels, with a value channel of <see cref="ValueQueueCapacity"/> values.
    /// </summary>
    public TagValuePipeline(
        ITagValuePublisher publisher,
        DeadbandFilter deadbandFilter,
        TimeProvider timeProvider,
        IOptions<PublishingOptions> options,
        OpcUaDeviceMetrics metrics,
        ILogger<TagValuePipeline> logger)
        : this(publisher, deadbandFilter, timeProvider, options, metrics, logger, ValueQueueCapacity)
    {
    }

    /// <summary>
    /// Creates the pipeline with a value channel of <paramref name="valueQueueCapacity"/> values. For tests only.
    /// </summary>
    // SDS-OPC-332 — Test-only capacity override, out of reach of configuration
    internal TagValuePipeline(
        ITagValuePublisher publisher,
        DeadbandFilter deadbandFilter,
        TimeProvider timeProvider,
        IOptions<PublishingOptions> options,
        OpcUaDeviceMetrics metrics,
        ILogger<TagValuePipeline> logger,
        int valueQueueCapacity)
    {
        _publisher = publisher;
        _metrics = metrics;
        _deadbandFilter = deadbandFilter;
        _timeProvider = timeProvider;
        _logger = logger;
        _maxBatchSize = options.Value.MaxBatchSize;
        _queueCapacity = valueQueueCapacity;

        // SDS-OPC-331, SDS-OPC-199, SDS-OPC-226, SDS-OPC-227 — Bounded DropOldest value channel with drop callback
        _values = Channel.CreateBounded<QueuedTagValue>(
            new BoundedChannelOptions(valueQueueCapacity)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            },
            OnValueDropped);

        // SDS-OPC-162 — Unbounded priority channel for Bad publications
        _priority = Channel.CreateUnbounded<BadItem>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

        // SDS-OPC-103, SDS-OPC-240 — Republish current values when the broker becomes available
        _publisher.BrokerAvailable += OnBrokerAvailable;
        // SDS-OPC-237 — Set the broker-down flag on every outage
        _publisher.BrokerUnavailable += OnBrokerUnavailable;
    }

    /// <summary>
    /// Name of the served device, used in the overflow log entries.
    /// </summary>
    // SDS-OPC-233, SDS-OPC-141, SDS-OPC-278 — Device name for own and publisher log entries
    public string DeviceName
    {
        get => _deviceName;
        set
        {
            _deviceName = value;
            _publisher.DeviceName = value;
        }
    }

    /// <summary>
    /// Number of values waiting in the value channel.
    /// </summary>
    internal int QueuedCount => _values.Reader.Count;

    /// <summary>
    /// Converts, change-filters and scales one server value.
    /// </summary>
    /// <param name="tag">Tag the value belongs to.</param>
    /// <param name="value">Value as received from the server.</param>
    /// <param name="publishTime">Publish time of the notification, used when the value has no source timestamp.</param>
    /// <param name="receivedAt">UTC time at which the notification was received.</param>
    /// <returns>The value to queue, or <c>null</c> when change filtering suppresses it.</returns>
    // SDS-OPC-91 — Convert, change-filter, and scale in that order
    public QueuedTagValue? Process(Tag tag, DataValue value, DateTime publishTime, DateTime receivedAt)
    {
        var quality = OpcUaMapper.ToQuality(value.StatusCode);
        // SDS-OPC-79, SDS-OPC-98 — Source timestamp or publish time, in UTC
        var timestamp = ToUtc(value.SourceTimestamp.IsNull ? publishTime : value.SourceTimestamp.ToDateTime());

        // SDS-OPC-90 — Conversion failure becomes Bad with no value
        if (!TagValueConverter.TryConvert(value.WrappedValue, tag.DataType, out var converted))
        {
            converted = null;
            quality = Quality.Bad;
            // SDS-OPC-347 — One Warning per tag for an unconvertible structure
            if (TagValueConverter.ContainsStructure(value.WrappedValue) && _structureWarned.TryAdd(tag.Id, true))
            {
                OpcUaLog.StructureNotConvertible(_logger, DeviceName, tag.Name, tag.Id);
            }
        }

        // SDS-OPC-326 — JSON value with a configured range is a conversion failure
        if (converted is JsonNode && (tag.RawMin.HasValue || tag.RawMax.HasValue || tag.ScaledMin.HasValue || tag.ScaledMax.HasValue))
        {
            converted = null;
            quality = Quality.Bad;
        }

        // SDS-OPC-255 — Non-finite scaled value is a conversion failure
        if (!TryScale(tag, converted, out var scaled))
        {
            converted = null;
            scaled = null;
            quality = Quality.Bad;
        }

        // SDS-OPC-104 — Keep the current value of every tag
        _current[tag.Id] = new CurrentValue(tag, converted, quality, timestamp);

        if (!_deadbandFilter.ShouldSend(tag, converted, quality))
        {
            return null;
        }

        return new QueuedTagValue(new TagValueChanged(tag.Id, scaled, quality, timestamp), receivedAt);
    }

    /// <summary>
    /// Writes a queued value into the value channel without waiting.
    /// A write into the full channel discards the oldest queued value.
    /// </summary>
    /// <param name="value">Value returned by <see cref="Process"/>.</param>
    /// <returns><c>false</c> while the broker is down or when the channel no longer accepts values.</returns>
    // SDS-OPC-99, SDS-OPC-232 — Only entry into the value channel
    public bool TryWrite(QueuedTagValue value)
    {
        // SDS-OPC-238 — Queue nothing while the broker is down
        if (Volatile.Read(ref _brokerDown) != 0)
        {
            return false;
        }

        if (!_values.Writer.TryWrite(value))
        {
            return false;
        }

        TryEndOverflowEpisode();
        return true;
    }

    /// <summary>
    /// Evicts the current values of removed tags, so no republish sends them again.
    /// </summary>
    /// <param name="tagIds">Ids of the removed tags.</param>
    // SDS-OPC-254 — Evict current values of removed tags
    public void RemoveTags(IReadOnlyCollection<Guid> tagIds)
    {
        foreach (var tagId in tagIds)
        {
            _current.TryRemove(tagId, out _);
        }
    }

    /// <summary>
    /// Queues one Bad value-changed message with no value and the current time for a tag that cannot be monitored.
    /// </summary>
    /// <param name="tag">Invalid or rejected tag.</param>
    /// <returns>A task that completes when the broker has confirmed the message.</returns>
    // SDS-OPC-74 — Bad, no value, current time of the TimeProvider
    public Task PublishTagErrorAsync(Tag tag)
    {
        var timestamp = _timeProvider.GetUtcNow().UtcDateTime;
        _deadbandFilter.ShouldSend(tag, null, Quality.Bad);
        _lastBadPublishedAt[tag.Id] = timestamp;
        _current[tag.Id] = new CurrentValue(tag, null, Quality.Bad, timestamp);
        var publication = new BadPublication(1);
        _priority.Writer.TryWrite(new BadItem(new TagValueChanged(tag.Id, null, Quality.Bad, timestamp), publication));
        return publication.Completion;
    }

    /// <summary>
    /// Queues one Bad value-changed message with no value per tag on the priority channel.
    /// </summary>
    /// <param name="tags">Tags to publish as Bad.</param>
    /// <param name="timestamp">Timestamp of every Bad message.</param>
    /// <returns>A task that completes when the broker has confirmed every Bad message.</returns>
    // SDS-OPC-81, SDS-OPC-162 — Bad publication stamped with the passed timestamp
    public Task PublishAllBadAsync(IReadOnlyCollection<Tag> tags, DateTime timestamp)
    {
        if (tags.Count == 0)
        {
            return Task.CompletedTask;
        }

        var badTimestamp = ToUtc(timestamp);
        var publishedAt = _timeProvider.GetUtcNow().UtcDateTime;
        List<TagValueChanged>? messages = null;
        foreach (var tag in tags)
        {
            // SDS-OPC-183 — Record the Bad, skip tags already Bad without value
            if (!_deadbandFilter.ShouldSend(tag, null, Quality.Bad))
            {
                continue;
            }

            // SDS-OPC-182 — Remember when this tag was last published Bad
            _lastBadPublishedAt[tag.Id] = publishedAt;
            _current[tag.Id] = new CurrentValue(tag, null, Quality.Bad, badTimestamp);
            (messages ??= new List<TagValueChanged>(tags.Count)).Add(new TagValueChanged(tag.Id, null, Quality.Bad, badTimestamp));
        }

        if (messages is null)
        {
            return Task.CompletedTask;
        }

        var publication = new BadPublication(messages.Count);
        foreach (var message in messages)
        {
            _priority.Writer.TryWrite(new BadItem(message, publication));
        }

        return publication.Completion;
    }

    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => Task.WhenAll(RunValueReaderAsync(stoppingToken), RunBadReaderAsync(stoppingToken));

    // SDS-OPC-240 — Clear the broker-down flag before the republish
    private void OnBrokerAvailable()
    {
        Volatile.Write(ref _brokerDown, 0);
        RepublishCurrentValues();
    }

    // SDS-OPC-237 — Broker outage sets the broker-down flag
    private void OnBrokerUnavailable() => Volatile.Write(ref _brokerDown, 1);

    // SDS-OPC-103, SDS-OPC-232 — Scale and queue every current value, bypassing DeadbandFilter
    private void RepublishCurrentValues()
    {
        var receivedAt = _timeProvider.GetUtcNow().UtcDateTime;
        foreach (var (tagId, current) in _current)
        {
            var message = TryScale(current.Tag, current.Value, out var scaled)
                ? new TagValueChanged(tagId, scaled, current.Quality, current.Timestamp)
                : new TagValueChanged(tagId, null, Quality.Bad, current.Timestamp);
            TryWrite(new QueuedTagValue(message, receivedAt));
        }
    }

    // SDS-OPC-227, SDS-OPC-228, SDS-OPC-229 — Count drops, Warning only at episode start
    private void OnValueDropped(QueuedTagValue dropped)
    {
        Interlocked.Increment(ref _totalDropped);
        if (Interlocked.Increment(ref _episodeDropped) == 1)
        {
            OpcUaLog.ValueQueueOverflowStarted(_logger, DeviceName);
        }
    }

    /// <summary>
    /// Reports whether the value channel holds at most 50 % of its capacity, which ends an overflow episode.
    /// </summary>
    /// <returns><c>true</c> when the channel count is at most half the capacity.</returns>
    // SDS-OPC-230 — Episode ends at a channel count of at most half
    internal bool EndsOverflowEpisode() => (long)_values.Reader.Count * 2 <= _queueCapacity;

    // SDS-OPC-230, SDS-OPC-330 — End the episode once the channel holds at most half
    private void TryEndOverflowEpisode()
    {
        if (EndsOverflowEpisode())
        {
            EndOverflowEpisode();
        }
    }

    // SDS-OPC-230, SDS-OPC-231, SDS-OPC-234 — Log the episode count, request a republish
    private void EndOverflowEpisode()
    {
        if (Interlocked.Read(ref _episodeDropped) == 0)
        {
            return;
        }

        var dropped = Interlocked.Exchange(ref _episodeDropped, 0);
        if (dropped > 0)
        {
            OpcUaLog.ValueQueueOverflowEnded(_logger, DeviceName, dropped);
            Volatile.Write(ref _republishPending, 1);
        }
    }

    // SDS-OPC-101 — Value reader publishes batches of up to MaxBatchSize
    private async Task RunValueReaderAsync(CancellationToken stoppingToken)
    {
        var batch = new List<TagValueChanged>(_maxBatchSize);
        var receivedAt = new List<DateTime>(_maxBatchSize);
        var reader = _values.Reader;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // SDS-OPC-235 — Republish current values once the channel has drained
                if (reader.Count == 0 && Interlocked.Exchange(ref _republishPending, 0) == 1)
                {
                    RepublishCurrentValues();
                }

                if (!await reader.WaitToReadAsync(stoppingToken))
                {
                    return;
                }

                // SDS-OPC-239 — Empty the channel without publishing while the broker is down
                if (Volatile.Read(ref _brokerDown) != 0)
                {
                    while (reader.TryRead(out _))
                    {
                    }

                    // SDS-OPC-330 — The drain is a read that can end the episode
                    TryEndOverflowEpisode();
                    continue;
                }

                // SDS-OPC-157 — Batch starts once one value is readable, no fill timer
                batch.Clear();
                receivedAt.Clear();
                while (batch.Count < _maxBatchSize && reader.TryRead(out var queued))
                {
                    // SDS-OPC-182 — Drop values received before the tag's latest Bad publication
                    if (_lastBadPublishedAt.TryGetValue(queued.Message.TagId, out var badAt) && queued.ReceivedAt < badAt)
                    {
                        continue;
                    }

                    batch.Add(queued.Message);
                    receivedAt.Add(queued.ReceivedAt);
                }

                // SDS-OPC-330 — A batch read can end the episode without a write
                TryEndOverflowEpisode();
                if (batch.Count > 0)
                {
                    var confirmed = await _publisher.PublishBatchAsync(batch, stoppingToken);
                    RecordPublished(confirmed, receivedAt);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Publishing a batch of {Count} value-changed messages of device {DeviceName} failed", batch.Count, DeviceName);
            }
        }
    }

    // SDS-OPC-162, SDS-OPC-180 — Bad reader confirms each publication within its budget
    private async Task RunBadReaderAsync(CancellationToken stoppingToken)
    {
        var batch = new List<TagValueChanged>(_maxBatchSize);
        var reader = _priority.Reader;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await reader.WaitToReadAsync(stoppingToken))
                {
                    return;
                }

                while (reader.TryRead(out var first))
                {
                    // One run holds consecutive messages of the same publication.
                    batch.Clear();
                    batch.Add(first.Message);
                    while (batch.Count < _maxBatchSize
                        && reader.TryPeek(out var next)
                        && ReferenceEquals(next.Publication, first.Publication)
                        && reader.TryRead(out next))
                    {
                        batch.Add(next.Message);
                    }

                    // SDS-OPC-181 — Bad batches use the priority publish path
                    var confirmed = await _publisher.PublishPriorityBatchAsync(batch, stoppingToken);
                    // SDS-OPC-149 — Confirmed Bad messages are published values too
                    _metrics.ValuesPublished(confirmed);
                    // SDS-OPC-251 — An unconfirmed Bad leaves the publication incomplete
                    if (confirmed == batch.Count)
                    {
                        first.Publication.Confirm(confirmed);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Publishing Bad value-changed messages of device {DeviceName} failed", DeviceName);
            }
        }
    }

    // SDS-OPC-149, SDS-OPC-150 — Count confirmed values, latency of a fully confirmed batch
    private void RecordPublished(int confirmed, List<DateTime> receivedAt)
    {
        _metrics.ValuesPublished(confirmed);
        if (confirmed != receivedAt.Count)
        {
            return;
        }

        var confirmedAt = _timeProvider.GetUtcNow().UtcDateTime;
        foreach (var received in receivedAt)
        {
            _metrics.PublishLatency((confirmedAt - received).TotalMilliseconds);
        }
    }

    // SDS-OPC-91, SDS-OPC-255 — Scale numeric values, false for a non-finite result
    private static bool TryScale(Tag tag, object? value, out object? scaled)
    {
        scaled = value;
        if (value is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
            && LinearScaler.TryScale(tag, Convert.ToDouble(value, CultureInfo.InvariantCulture), out var result))
        {
            scaled = result;
            return double.IsFinite(result);
        }

        return true;
    }

    // SDS-OPC-98 — Convert any timestamp kind to UTC
    private static DateTime ToUtc(DateTime timestamp) => timestamp.Kind switch
    {
        DateTimeKind.Utc => timestamp,
        DateTimeKind.Local => timestamp.ToUniversalTime(),
        _ => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)
    };

    /// <inheritdoc />
    public override void Dispose()
    {
        _publisher.BrokerAvailable -= OnBrokerAvailable;
        _publisher.BrokerUnavailable -= OnBrokerUnavailable;
        base.Dispose();
    }

    private readonly record struct CurrentValue(Tag Tag, object? Value, Quality Quality, DateTime Timestamp);

    private sealed record BadItem(TagValueChanged Message, BadPublication Publication);

    // SDS-OPC-162 — Completes once the broker confirmed every Bad message
    private sealed class BadPublication(int count)
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _remaining = count;

        public Task Completion => _completion.Task;

        // Called only by the Bad reader, so no synchronization is needed.
        public void Confirm(int confirmed)
        {
            _remaining -= confirmed;
            if (_remaining <= 0)
            {
                _completion.TrySetResult();
            }
        }
    }
}
