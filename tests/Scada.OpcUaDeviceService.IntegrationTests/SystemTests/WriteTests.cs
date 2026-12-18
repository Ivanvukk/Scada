using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section G of the OPC UA integration test plan: writing. Write requests go over the broker (ADR-0002).
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class WriteTests(RigFixture rig, ITestOutputHelper output)
{
    /// <summary>Reply deadline of FDS-OPC-16.15.</summary>
    private static readonly TimeSpan ReplyDeadline = TimeSpan.FromMilliseconds(5000);

    /// <summary>Time for the request and the reply to cross the broker, on top of the reply deadline.</summary>
    /// <remarks>Still rules out a reply that waits for the 7000 ms delayed server result.</remarks>
    private static readonly TimeSpan BrokerAllowance = TimeSpan.FromMilliseconds(500);

    private const int ServerStatus = 0;
    private const int Rejected = 1;
    private const int OutcomeUnknown = 2;

    // Reject reasons of ADR-0002, literal so a wrong product value fails here.
    private const int ReasonUnknownTag = 0;
    private const int ReasonTagDisabled = 1;
    private const int ReasonInputTag = 2;
    private const int ReasonReadOnly = 3;
    private const int ReasonNotConnected = 4;
    private const int ReasonRequestTooOld = 5;
    private const int ReasonConversionFailed = 6;
    private const int ReasonOutOfRange = 7;
    private const int ReasonTimeout = 8;
    private const string LatencyToxic = "slow-writes";

    public static TheoryData<string, DataType, object, object> WritableScalars() => new()
    {
        { "Scalar.Boolean", DataType.Boolean, true, true },
        { "Scalar.SByte", DataType.Int16, -100, (sbyte)-100 },
        { "Scalar.Byte", DataType.Byte, 200, (byte)200 },
        { "Scalar.Int16", DataType.Int16, -30000, (short)-30000 },
        { "Scalar.UInt16", DataType.Int32, 60000, (ushort)60000 },
        { "Scalar.Int32", DataType.Int32, -2000000000, -2000000000 },
        { "Scalar.UInt32", DataType.Int64, 4000000000L, 4000000000u },
        { "Scalar.Int64", DataType.Int64, -9000000000000000000L, -9000000000000000000L },
        { "Scalar.UInt64", DataType.Int64, 9000000000000000000L, 9000000000000000000ul },
        { "Scalar.Float", DataType.Float, 1.5, 1.5f },
        { "Scalar.Double", DataType.Double, 2.25, 2.25 },
        { "Scalar.String", DataType.String, "written", "written" }
    };

    [Theory]
    [MemberData(nameof(WritableScalars))]
    [Trait("TestCase", "IT-OPC-60")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "FDS-OPC-16.3")]
    [Trait("Requirement", "FDS-OPC-16.15")]
    public async Task Write_reaches_the_node_in_its_data_type_and_the_reply_holds_Good(string node, DataType dataType, object value, object expected)
    {
        await using var run = await StartAsync($"It60{node.Replace(".", string.Empty, StringComparison.Ordinal)}", Output(node, dataType));
        var tag = run.Tags[0];

        var reply = await run.WriteAsync(tag, value);

        Assert.Equal(ServerStatus, reply.Result);
        Assert.Equal(StatusCodes.Good, reply.StatusCode ?? uint.MaxValue);
        var read = await run.Client.ReadAsync(run.Client.TestNode(node));
        Assert.Equal(expected, read.WrappedValue.AsBoxedObject());
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-61")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-16.20")]
    public async Task Write_to_an_integer_node_rounds_half_away_from_zero()
    {
        await using var run = await StartAsync("It61", Output("Scalar.Int32", DataType.Double));
        var node = run.Client.TestNode("Scalar.Int32");

        await run.WriteAsync(run.Tags[0], 2.5);
        Assert.Equal(3, (await run.Client.ReadAsync(node)).WrappedValue.AsBoxedObject());
        await run.WriteAsync(run.Tags[0], -2.5);
        Assert.Equal(-3, (await run.Client.ReadAsync(node)).WrappedValue.AsBoxedObject());
    }

    /// <summary>Why a write is rejected without a server write, one case each.</summary>
    public enum RejectCase
    {
        ReadOnlyTag,
        UnknownTag,
        DisabledTag,
        NotConvertible,
        InputTag,
        OutOfRange,
        NotConnected,
        TooOld
    }

    [Theory]
    [InlineData(RejectCase.ReadOnlyTag)]
    [InlineData(RejectCase.UnknownTag)]
    [InlineData(RejectCase.DisabledTag)]
    [InlineData(RejectCase.NotConvertible)]
    [InlineData(RejectCase.InputTag)]
    [InlineData(RejectCase.OutOfRange)]
    [InlineData(RejectCase.NotConnected)]
    [InlineData(RejectCase.TooOld)]
    [Trait("TestCase", "IT-OPC-62")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-16.2")]
    [Trait("Requirement", "FDS-OPC-16.5")]
    [Trait("Requirement", "FDS-OPC-16.6")]
    [Trait("Requirement", "FDS-OPC-16.7")]
    [Trait("Requirement", "FDS-OPC-16.8")]
    [Trait("Requirement", "FDS-OPC-16.10")]
    [Trait("Requirement", "FDS-OPC-16.13")]
    [Trait("Requirement", "FDS-OPC-16.14")]
    public async Task Request_that_cannot_be_written_is_rejected_without_a_server_write(RejectCase rejectCase)
    {
        // A value unique to this run, so a write that reached the node changes it.
        var unique = Random.Shared.Next(100_000, 1_000_000_000);
        // The disabled and Input tags have a convertible value, so only the tag check itself can reject them.
        var (node, tag, value, reason) = rejectCase switch
        {
            // FDS-OPC-16.2 means the tag's own data access: a read-only tag on a writable node.
            RejectCase.ReadOnlyTag => ("Scalar.Int32", Output("Scalar.Int32", DataType.Int32) with { DataAccess = DataAccess.ReadOnly }, (object)unique, ReasonReadOnly),
            RejectCase.UnknownTag => ("Scalar.Int32", Output("Scalar.Int32", DataType.Int32), unique, ReasonUnknownTag),
            RejectCase.DisabledTag => ("Scalar.Int32", Output("Scalar.Int32", DataType.Int32) with { IsEnabled = false }, unique, ReasonTagDisabled),
            RejectCase.NotConvertible => ("Scalar.Int32", Output("Scalar.Int32", DataType.String), $"abc{unique}", ReasonConversionFailed),
            RejectCase.InputTag => ("Scalar.Int32", Output("Scalar.Int32", DataType.Int32) with { TagType = TagType.Input }, unique, ReasonInputTag),
            RejectCase.OutOfRange => ("Scalar.Int16", Output("Scalar.Int16", DataType.Int32), short.MaxValue + 1 + (unique % 30000), ReasonOutOfRange),
            RejectCase.NotConnected => ("Scalar.Int32", Output("Scalar.Int32", DataType.Int32), unique, ReasonNotConnected),
            RejectCase.TooOld => ("Scalar.Int32", Output("Scalar.Int32", DataType.Int32), unique, ReasonRequestTooOld),
            _ => throw new ArgumentOutOfRangeException(nameof(rejectCase))
        };
        await using var run = await StartAsync($"It62{rejectCase}", tag);
        var nodeId = run.Client.TestNode(node);
        var before = (await run.Client.ReadAsync(nodeId)).WrappedValue.AsBoxedObject();
        var target = rejectCase == RejectCase.UnknownTag ? tag with { Id = Guid.NewGuid() } : tag;
        var requestTimestamp = rejectCase == RejectCase.TooOld ? DateTimeOffset.UtcNow.AddMilliseconds(-6000) : DateTimeOffset.UtcNow;
        if (rejectCase == RejectCase.NotConnected)
        {
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
        }

        WriteReply reply;
        try
        {
            if (rejectCase == RejectCase.NotConnected)
            {
                // The loss itself (Connected -> Connecting), not the start-up Connecting, which can lie within the last second.
                await Eventually.HoldsAsync(() => run.Service.StateChanges().Any(c => c.Previous == DeviceState.Connected && c.New == DeviceState.Connecting),
                    Eventually.DefaultDeadline, "not Connected");
            }

            reply = await run.WriteAsync(target, value, requestTimestamp);
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
        }

        Assert.Equal(Rejected, reply.Result);
        Assert.Equal(reason, reply.Reason);
        Assert.Equal(before, (await run.Client.ReadAsync(nodeId)).WrappedValue.AsBoxedObject());
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-63")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-16.9")]
    public async Task Writes_to_one_tag_reach_the_server_in_arrival_order()
    {
        await using var run = await StartAsync("It63", Output("Scalar.Int32", DataType.Int32));
        var recorder = run.Client.Subscribe(run.Client.TestNode("Scalar.Int32"));
        // The monitored item is created in the background: its initial value shows it watches before the first write.
        await Eventually.HoldsAsync(() => recorder.Values.Count > 0, Eventually.DefaultDeadline, "the recorder reports the initial value");
        var initialCount = recorder.Values.Count;

        var replies = new List<Task<WriteReply>>();
        for (var value = 1; value <= 20; value++)
        {
            replies.Add(await run.Consumer.SendWriteAsync(run.Device.DeviceId, run.Tags[0].Id, value, DateTimeOffset.UtcNow));
        }

        await Task.WhenAll(replies).WaitAsync(ReplyDeadline);
        await Eventually.HoldsAsync(() => recorder.Values.Skip(initialCount).Any(v => Equals(v.AsBoxedObject(), 20)), Eventually.DefaultDeadline, "the last write is seen");
        var seen = recorder.Values.Skip(initialCount).Select(v => v.AsBoxedObject()).OfType<int>().SkipWhile(v => v != 1).ToList();
        Assert.Equal(Enumerable.Range(1, 20), seen);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-64")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-16.18")]
    [Trait("Requirement", "FDS-OPC-16.19")]
    public async Task Late_server_result_gives_outcome_unknown_in_time_and_is_logged_when_it_arrives()
    {
        await using var run = await StartAsync("It64", Output("Scalar.Int32", DataType.Int32), silenceLimit: 20000);
        await rig.Proxies.AddToxicAsync(rig.OpcPlc.ProxyName, LatencyToxic, "latency", "upstream", new Dictionary<string, int> { ["latency"] = 7000 });
        try
        {
            var sentAt = DateTimeOffset.UtcNow;
            var reply = await run.WriteAsync(run.Tags[0], 4242);

            Assert.Equal(OutcomeUnknown, reply.Result);
            Assert.InRange(reply.ReceivedAt - sentAt, TimeSpan.Zero, ReplyDeadline + BrokerAllowance);
            await Eventually.HoldsAsync(() => run.Service.Logs.Entries.Any(e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning
                    && e.Message.Contains(run.Tags[0].Name, StringComparison.Ordinal) && e.Properties.ContainsKey("StatusCode")),
                TimeSpan.FromSeconds(10), "the late result is logged at Warning with the tag and the status code");
        }
        finally
        {
            await rig.Proxies.RemoveToxicAsync(rig.OpcPlc.ProxyName, LatencyToxic);
        }
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-65")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-16.16")]
    [Trait("Requirement", "FDS-OPC-16.17")]
    public async Task Write_not_sent_by_the_deadline_is_rejected_and_never_sent()
    {
        // Writes to one tag are sent one after the other (FDS-OPC-16.9), so the second waits behind the delayed first one.
        await using var run = await StartAsync("It65", Output("Scalar.Int32", DataType.Int32), silenceLimit: 20000);
        var recorder = run.Client.Subscribe(run.Client.TestNode("Scalar.Int32"));
        // The monitored item is created in the background: its initial value shows it watches before the first write.
        await Eventually.HoldsAsync(() => recorder.Values.Count > 0, Eventually.DefaultDeadline, "the recorder reports the initial value");
        await rig.Proxies.AddToxicAsync(rig.OpcPlc.ProxyName, LatencyToxic, "latency", "upstream", new Dictionary<string, int> { ["latency"] = 7000 });
        try
        {
            _ = await run.Consumer.SendWriteAsync(run.Device.DeviceId, run.Tags[0].Id, 1111, DateTimeOffset.UtcNow);
            var sentAt = DateTimeOffset.UtcNow;
            var second = await run.Consumer.SendWriteAsync(run.Device.DeviceId, run.Tags[0].Id, 2222, DateTimeOffset.UtcNow);
            var reply = await second.WaitAsync(ReplyDeadline + BrokerAllowance);
            Assert.Equal(Rejected, reply.Result);
            Assert.Equal(ReasonTimeout, reply.Reason);
            Assert.InRange(reply.ReceivedAt - sentAt, TimeSpan.Zero, ReplyDeadline);
            await Eventually.NeverAsync(() => false, TimeSpan.FromSeconds(6) - (DateTimeOffset.UtcNow - sentAt), () => string.Empty);
        }
        finally
        {
            await rig.Proxies.RemoveToxicAsync(rig.OpcPlc.ProxyName, LatencyToxic);
        }

        // The delayed first write reaching the node shows the write path is free, so a queued 2222 would follow it now.
        await Eventually.HoldsAsync(() => recorder.Values.Any(v => Equals(v.AsBoxedObject(), 1111)), TimeSpan.FromSeconds(10),
            "the delayed first write reaches the node");
        await Eventually.NeverAsync(() => recorder.Values.Any(v => Equals(v.AsBoxedObject(), 2222)), TimeSpan.FromSeconds(3),
            () => "the rejected write reached the server");
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-66")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-16.12")]
    public async Task Write_interrupted_by_a_connection_loss_is_not_repeated_after_reconnecting()
    {
        await using var run = await StartAsync("It66", Output("Scalar.Int32", DataType.Int32));
        var recorder = run.Client.Subscribe(run.Client.TestNode("Scalar.Int32"));
        // The monitored item is created in the background: its initial value shows it watches before the first write.
        await Eventually.HoldsAsync(() => recorder.Values.Count > 0, Eventually.DefaultDeadline, "the recorder reports the initial value");
        await rig.Proxies.AddToxicAsync(rig.OpcPlc.ProxyName, LatencyToxic, "latency", "upstream", new Dictionary<string, int> { ["latency"] = 2000 });
        var lostFrom = DateTimeOffset.UtcNow;
        try
        {
            _ = await run.Consumer.SendWriteAsync(run.Device.DeviceId, run.Tags[0].Id, 6666, DateTimeOffset.UtcNow);
            await Eventually.NeverAsync(() => false, TimeSpan.FromMilliseconds(500), () => string.Empty);
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
            await Eventually.HoldsAsync(() => run.Service.StateChanges().Any(c => c.At >= lostFrom && c.New == DeviceState.Connecting),
                Eventually.DefaultDeadline, "the connection is lost");
        }
        finally
        {
            await rig.Proxies.RemoveToxicAsync(rig.OpcPlc.ProxyName, LatencyToxic);
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
        }

        var reconnectedFrom = DateTimeOffset.UtcNow;
        await Eventually.HoldsAsync(() => run.Service.StateChanges().Any(c => c.At >= reconnectedFrom && c.New == DeviceState.Connected),
            Eventually.DefaultDeadline, "Connected again");
        // Only values seen after the reconnect count: the interrupted write may or may not have reached the node before the loss.
        var reconnectedIndex = recorder.Values.Count;
        await Eventually.NeverAsync(() => recorder.Values.Skip(reconnectedIndex).Any(v => Equals(v.AsBoxedObject(), 6666)), TimeSpan.FromSeconds(3),
            () => "the write was repeated after the reconnect");
    }

    private static TestTag Output(string node, DataType dataType) => new(node, node, dataType, TagType.Output);

    /// <summary>Starts the service with Output tags whose addresses are resolved on the test client.</summary>
    private async Task<WriteRun> StartAsync(string deviceName, TestTag tag, int silenceLimit = 1500)
    {
        var client = await rig.ConnectTestClientAsync();
        var resolved = tag with { Address = client.TestAddress(tag.Address) };
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = deviceName,
            SilenceLimit = silenceLimit,
            Tags = [resolved]
        };
        var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [resolved.Id]);
        var service = await ServiceUnderTest.StartAsync(rig, device, output);
        var run = new WriteRun(client, consumer, service, device);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        return run;
    }

    /// <summary>A started service for write tests, with the test client and the broker consumer.</summary>
    private sealed class WriteRun(OpcUaTestClient client, BrokerConsumer consumer, ServiceUnderTest service, TestDeviceConfiguration device)
        : IAsyncDisposable
    {
        public OpcUaTestClient Client => client;

        public BrokerConsumer Consumer => consumer;

        public ServiceUnderTest Service => service;

        public TestDeviceConfiguration Device => device;

        public IReadOnlyList<TestTag> Tags => device.Tags;

        /// <summary>Sends one write request and waits for its reply within the reply deadline (+ 200 ms for the broker).</summary>
        public async Task<WriteReply> WriteAsync(TestTag tag, object? value, DateTimeOffset? requestTimestamp = null)
        {
            var reply = await consumer.SendWriteAsync(device.DeviceId, tag.Id, value, requestTimestamp ?? DateTimeOffset.UtcNow);
            return await reply.WaitAsync(ReplyDeadline + BrokerAllowance);
        }

        public async ValueTask DisposeAsync()
        {
            await service.DisposeAsync();
            await consumer.DisposeAsync();
            await client.DisposeAsync();
        }
    }
}
