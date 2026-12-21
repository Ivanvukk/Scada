using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using Scada.OpcUaDeviceService.Writing;

namespace Scada.OpcUaDeviceService.Tests.Writing;

public sealed class WriteRequestHandlerTests : IAsyncDisposable
{
    private static readonly TimeSpan Cutoff = TimeSpan.FromMilliseconds(4500);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));
    private readonly FakeTagValuePublisher _publisher = new();
    private readonly FakeDeviceConfigurationProvider _config = new();
    private readonly FakeOpcUaConnection _connection = new();
    private readonly ListLogger<WriteRequestHandler> _log = new();
    private readonly Channel<DeviceCommand> _commands = Channel.CreateUnbounded<DeviceCommand>();
    private readonly TagValuePipeline _pipeline;
    private readonly OpcUaDeviceWorker _worker;
    private readonly WriteRequestHandler _handler;

    private readonly Tag _output = OutputTag("Out");
    private readonly Tag _input = OutputTag("In");
    private readonly Tag _disabled = OutputTag("Disabled");
    private readonly Tag _readOnly = OutputTag("ReadOnly");

    public WriteRequestHandlerTests()
    {
        _input.TagType = TagType.Input;
        _disabled.IsEnabled = false;
        _readOnly.DataAccess = DataAccess.ReadOnly;
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), [_output, _input, _disabled, _readOnly]);
        foreach (var tag in new[] { _output, _input, _disabled, _readOnly })
        {
            _connection.DataTypes[tag.Id] = BuiltInType.Int16;
        }

        _pipeline = new TagValuePipeline(_publisher, new DeadbandFilter(), _time, Options.Create(new PublishingOptions()),
            FakeMeterFactory.Metrics(), NullLogger<TagValuePipeline>.Instance);
        _publisher.RaiseBrokerAvailable();
        _worker = new OpcUaDeviceWorker(_config, new OpcUaUserIdentityFactory(new FakeCredentialProvider()), _pipeline,
            new FakeDeviceStatePublisher(), () => _connection, _commands, _time, NullLogger<OpcUaDeviceWorker>.Instance);
        _handler = new WriteRequestHandler(_worker, _time, _log);
    }

    private static Tag OutputTag(string name) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        TagType = TagType.Output,
        DataType = DataType.Int32,
        Address = "ns=2;s=" + name
    };

    private async Task StartConnectedAsync()
    {
        await _pipeline.StartAsync(CancellationToken.None);
        await _worker.StartAsync(CancellationToken.None);
        await Eventually(() => _worker.State == DeviceState.Connected);
    }

    public async ValueTask DisposeAsync()
    {
        _handler.Dispose();
        await _worker.StopAsync(CancellationToken.None);
        _worker.Dispose();
        await _pipeline.StopAsync(CancellationToken.None);
        _pipeline.Dispose();
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "Condition not reached within 10 s.");
            await Task.Delay(2);
        }
    }

    /// <summary>Records every reply of one request.</summary>
    private sealed class Replies
    {
        public ConcurrentQueue<WriteValueResponse> All { get; } = new();

        public Task Send(WriteValueResponse response)
        {
            All.Enqueue(response);
            return Task.CompletedTask;
        }

        public WriteValueResponse Single() => Assert.Single(All);
    }

    private Replies Write(Tag tag, string json, DateTime? requestTimestamp = null)
    {
        var replies = new Replies();
        var request = new WriteValueRequest(tag.Id, JsonDocument.Parse(json).RootElement.Clone(),
            requestTimestamp ?? _time.GetUtcNow().UtcDateTime);
        _handler.Handle(request, replies.Send);
        return replies;
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "FDS-OPC-16.3")]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "SDS-OPC-115")]
    [Trait("Requirement", "SDS-OPC-118")]
    [Trait("Requirement", "SDS-OPC-359")]
    public async Task Write_to_an_output_tag_sends_the_converted_value_and_replies_the_server_status()
    {
        await StartConnectedAsync();

        var replies = Write(_output, "1234");

        await Eventually(() => !replies.All.IsEmpty);
        var (tag, value) = Assert.Single(_connection.Writes);
        Assert.Same(_output, tag);
        Assert.Equal((short)1234, value.AsBoxedObject());
        Assert.Equal(WriteValueResponse.ServerStatus(StatusCodes.Good.Code), replies.Single());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "SDS-OPC-118")]
    public async Task Bad_server_status_is_replied_as_the_server_status()
    {
        await StartConnectedAsync();
        _connection.OnWrite = (_, _, _) => Task.FromResult<StatusCode>(StatusCodes.BadNotWritable);

        var replies = Write(_output, "1");

        await Eventually(() => !replies.All.IsEmpty);
        Assert.Equal(WriteValueResponse.ServerStatus(StatusCodes.BadNotWritable.Code), replies.Single());
    }

    public enum RejectCase
    {
        UnknownTag,
        DisabledTag,
        InputTag,
        ReadOnlyTag,
        TooOld,
        NotConvertible,
        OutOfRange,
        UnknownServerDataType
    }

    [Theory]
    [InlineData(RejectCase.UnknownTag, WriteRejectReason.UnknownTag)]
    [InlineData(RejectCase.DisabledTag, WriteRejectReason.TagDisabled)]
    [InlineData(RejectCase.InputTag, WriteRejectReason.InputTag)]
    [InlineData(RejectCase.ReadOnlyTag, WriteRejectReason.ReadOnly)]
    [InlineData(RejectCase.TooOld, WriteRejectReason.RequestTooOld)]
    [InlineData(RejectCase.NotConvertible, WriteRejectReason.ConversionFailed)]
    [InlineData(RejectCase.OutOfRange, WriteRejectReason.OutOfRange)]
    [InlineData(RejectCase.UnknownServerDataType, WriteRejectReason.ConversionFailed)]
    [Trait("Requirement", "FDS-OPC-16.2")]
    [Trait("Requirement", "FDS-OPC-16.6")]
    [Trait("Requirement", "FDS-OPC-16.7")]
    [Trait("Requirement", "FDS-OPC-16.8")]
    [Trait("Requirement", "FDS-OPC-16.10")]
    [Trait("Requirement", "FDS-OPC-16.13")]
    [Trait("Requirement", "FDS-OPC-16.14")]
    [Trait("Requirement", "SDS-OPC-108")]
    [Trait("Requirement", "SDS-OPC-109")]
    [Trait("Requirement", "SDS-OPC-110")]
    [Trait("Requirement", "SDS-OPC-111")]
    [Trait("Requirement", "SDS-OPC-113")]
    [Trait("Requirement", "SDS-OPC-116")]
    [Trait("Requirement", "SDS-OPC-221")]
    public async Task Request_that_cannot_be_written_is_rejected_at_once_without_a_server_write(RejectCase rejectCase, WriteRejectReason expected)
    {
        await StartConnectedAsync();
        var now = _time.GetUtcNow().UtcDateTime;
        if (rejectCase == RejectCase.UnknownServerDataType)
        {
            _connection.DataTypes.TryRemove(_output.Id, out _);
        }

        var replies = rejectCase switch
        {
            RejectCase.UnknownTag => Write(OutputTag("NotConfigured"), "1"),
            RejectCase.DisabledTag => Write(_disabled, "1"),
            RejectCase.InputTag => Write(_input, "1"),
            RejectCase.ReadOnlyTag => Write(_readOnly, "1"),
            RejectCase.TooOld => Write(_output, "1", now.AddMilliseconds(-5001)),
            RejectCase.NotConvertible => Write(_output, "\"abc\""),
            RejectCase.OutOfRange => Write(_output, "70000"),
            _ => Write(_output, "1")
        };

        Assert.Equal(WriteValueResponse.Rejected(expected), replies.Single());
        _time.Advance(Cutoff);
        await Task.Delay(20);
        Assert.Empty(_connection.Writes);
        Assert.Single(replies.All);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.10")]
    [Trait("Requirement", "SDS-OPC-113")]
    public async Task Request_aged_exactly_5000_ms_is_still_written()
    {
        await StartConnectedAsync();

        var replies = Write(_output, "1", _time.GetUtcNow().UtcDateTime.AddMilliseconds(-5000));

        await Eventually(() => !replies.All.IsEmpty);
        Assert.Equal(WriteResult.ServerStatus, replies.Single().Result);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.5")]
    [Trait("Requirement", "SDS-OPC-112")]
    [Trait("Requirement", "SDS-OPC-359")]
    public async Task Request_while_not_connected_is_rejected_without_a_server_write()
    {
        await StartConnectedAsync();
        _connection.Disconnect();
        await Eventually(() => _worker.State != DeviceState.Connected);

        var replies = Write(_output, "1");

        Assert.Equal(WriteValueResponse.Rejected(WriteRejectReason.NotConnected), replies.Single());
        Assert.Empty(_connection.Writes);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.9")]
    [Trait("Requirement", "SDS-OPC-119")]
    public async Task Writes_to_one_tag_are_sent_one_after_the_other_in_arrival_order()
    {
        await StartConnectedAsync();
        var inFlight = 0;
        var maxInFlight = 0;
        var release = new TaskCompletionSource();
        _connection.OnWrite = async (_, _, _) =>
        {
            var now = Interlocked.Increment(ref inFlight);
            InterlockedMax(ref maxInFlight, now);
            await release.Task;
            Interlocked.Decrement(ref inFlight);
            return StatusCodes.Good;
        };

        var replies = Enumerable.Range(1, 10).Select(i => Write(_output, i.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
        await Eventually(() => _connection.Writes.Count == 1);
        release.SetResult();
        await Eventually(() => replies.All(r => !r.All.IsEmpty));

        Assert.Equal(Enumerable.Range(1, 10).Select(i => (short)i), _connection.Writes.Select(w => (short)w.Value.AsBoxedObject()!));
        Assert.Equal(1, maxInFlight);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);
        while (value > current && Interlocked.CompareExchange(ref target, value, current) != current)
        {
            current = Volatile.Read(ref target);
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "FDS-OPC-16.16")]
    [Trait("Requirement", "FDS-OPC-16.17")]
    [Trait("Requirement", "SDS-OPC-117")]
    [Trait("Requirement", "SDS-OPC-120")]
    [Trait("Requirement", "SDS-OPC-188")]
    [Trait("Requirement", "SDS-OPC-189")]
    public async Task Write_not_sent_by_the_cutoff_is_rejected_with_timeout_and_never_sent()
    {
        await StartConnectedAsync();
        var firstResult = new TaskCompletionSource<StatusCode>();
        _connection.OnWrite = (_, _, _) => firstResult.Task;
        var first = Write(_output, "1");
        await Eventually(() => _connection.Writes.Count == 1);

        var second = Write(_output, "2");
        _time.Advance(Cutoff - TimeSpan.FromMilliseconds(1));
        Assert.Empty(second.All);
        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(WriteValueResponse.Rejected(WriteRejectReason.Timeout), second.Single());
        _connection.OnWrite = null;
        firstResult.SetResult(StatusCodes.Good);
        await Eventually(() => _log.Count(LogLevel.Warning) == 1);
        await Task.Delay(50);
        Assert.Single(_connection.Writes);
        Assert.Single(first.All);
        Assert.Single(second.All);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "FDS-OPC-16.18")]
    [Trait("Requirement", "FDS-OPC-16.19")]
    [Trait("Requirement", "SDS-OPC-190")]
    [Trait("Requirement", "SDS-OPC-191")]
    [Trait("Requirement", "SDS-OPC-223")]
    [Trait("Requirement", "SDS-OPC-224")]
    public async Task Sent_write_without_result_by_the_cutoff_gives_outcome_unknown_and_the_late_result_is_logged()
    {
        await StartConnectedAsync();
        var result = new TaskCompletionSource<StatusCode>();
        _connection.OnWrite = (_, _, _) => result.Task;
        var replies = Write(_output, "7");
        await Eventually(() => _connection.Writes.Count == 1);

        _time.Advance(Cutoff - TimeSpan.FromMilliseconds(1));
        Assert.Empty(replies.All);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(WriteValueResponse.OutcomeUnknown, replies.Single());

        result.SetResult(StatusCodes.BadTimeout);
        await Eventually(() => _log.Count(LogLevel.Warning) == 1);

        Assert.Single(replies.All);
        var (_, _, message) = Assert.Single(_log.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains(_output.Name, message, StringComparison.Ordinal);
        var properties = Assert.Single(_log.Properties, p => p.Any(kv => kv.Key == "StatusCode"));
        Assert.Contains("BadTimeout", properties.Single(kv => kv.Key == "StatusCode").Value?.ToString(), StringComparison.Ordinal);
        Assert.Equal(_output.Id, properties.Single(kv => kv.Key == "TagId").Value);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "SDS-OPC-190")]
    public async Task Result_before_the_cutoff_is_the_only_reply()
    {
        await StartConnectedAsync();

        var replies = Write(_output, "1");
        await Eventually(() => !replies.All.IsEmpty);
        _time.Advance(Cutoff);
        await Task.Delay(20);

        Assert.Equal(WriteResult.ServerStatus, replies.Single().Result);
        Assert.Equal(0, _log.Count(LogLevel.Warning));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.12")]
    [Trait("Requirement", "FDS-OPC-16.18")]
    [Trait("Requirement", "SDS-OPC-120")]
    [Trait("Requirement", "SDS-OPC-191")]
    public async Task Write_that_fails_with_the_connection_is_not_repeated_and_gives_outcome_unknown()
    {
        await StartConnectedAsync();
        _connection.OnWrite = (_, _, _) => Task.FromException<StatusCode>(new ServiceResultException(StatusCodes.BadConnectionClosed));

        var replies = Write(_output, "1");
        await Eventually(() => _log.Count(LogLevel.Error) == 1);
        _time.Advance(Cutoff);

        Assert.Equal(WriteValueResponse.OutcomeUnknown, replies.Single());
        await Task.Delay(20);
        Assert.Single(_connection.Writes);
    }
}
