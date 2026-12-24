using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Calling;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Calling;

public sealed class MethodCallHandlerTests : IAsyncDisposable
{
    private static readonly TimeSpan Cutoff = TimeSpan.FromMilliseconds(4500);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
    private readonly FakeTagValuePublisher _publisher = new();
    private readonly FakeDeviceConfigurationProvider _config = new();
    private readonly FakeMethodSession _server = new();
    private readonly FakeOpcUaConnection _connection = new();
    private readonly ListLogger<MethodCallHandler> _log = new();
    private readonly TagValuePipeline _pipeline;
    private readonly OpcUaDeviceWorker _worker;
    private readonly MethodCallHandler _handler;

    public MethodCallHandlerTests()
    {
        _config.Configuration = new DeviceConfiguration(FakeDeviceConfigurationProvider.ValidDevice(), []);
        _connection.Session = _server.Session;
        _pipeline = new TagValuePipeline(_publisher, new DeadbandFilter(), _time, Options.Create(new PublishingOptions()),
            FakeMeterFactory.Metrics(), NullLogger<TagValuePipeline>.Instance);
        _publisher.RaiseBrokerAvailable();
        _worker = new OpcUaDeviceWorker(_config, new OpcUaUserIdentityFactory(new FakeCredentialProvider()), _pipeline,
            new FakeDeviceStatePublisher(), () => _connection, Channel.CreateUnbounded<DeviceCommand>(), _time, NullLogger<OpcUaDeviceWorker>.Instance);
        _handler = new MethodCallHandler(_worker, _time, _log);
    }

    public async ValueTask DisposeAsync()
    {
        _handler.Dispose();
        await _worker.StopAsync(CancellationToken.None);
        _worker.Dispose();
        await _pipeline.StopAsync(CancellationToken.None);
        _pipeline.Dispose();
    }

    private async Task StartConnectedAsync()
    {
        await _pipeline.StartAsync(CancellationToken.None);
        await _worker.StartAsync(CancellationToken.None);
        await Eventually(() => _worker.State == DeviceState.Connected);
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

    private static MethodCallRequest Request(string objectPath, string methodName, string inputs = "[]")
        => new("IMM_1", objectPath, methodName, JsonSerializer.Deserialize<List<JsonElement>>(inputs), DateTime.UtcNow);

    private Task<MethodCallResponse> CallAsync(MethodCallRequest request)
        => MethodCallHandler.CallAsync(_server.Views, _server.Attributes, _server, _server.NamespaceUris, _server.Converter, request,
            _ => null, CancellationToken.None);

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.1")]
    [Trait("Requirement", "FDS-CMP-07.13")]
    [Trait("Requirement", "SDS-CMP-72")]
    [Trait("Requirement", "SDS-CMP-73")]
    public async Task Object_path_and_method_name_resolve_under_the_interface_into_one_call_method_request()
    {
        await CallAsync(Request("Jobs", "StartJob"));

        var call = Assert.Single(Assert.Single(_server.Calls));
        Assert.Equal(FakeMethodSession.Jobs, call.ObjectId);
        Assert.Equal(FakeMethodSession.StartJob, call.MethodId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.13")]
    [Trait("Requirement", "SDS-CMP-72")]
    [Trait("Requirement", "SDS-CMP-73")]
    public async Task Empty_object_path_calls_the_method_on_the_interface_itself()
    {
        await CallAsync(Request("", "Reset"));

        var call = Assert.Single(Assert.Single(_server.Calls));
        Assert.Equal(FakeMethodSession.Interface, call.ObjectId);
        Assert.Equal(FakeMethodSession.Reset, call.MethodId);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.3")]
    [Trait("Requirement", "FDS-CMP-07.4")]
    [Trait("Requirement", "SDS-CMP-77")]
    [Trait("Requirement", "SDS-CMP-78")]
    public async Task Output_arguments_are_returned_as_json_with_the_server_status_code()
    {
        _server.OnCall = _ => new CallMethodResult
        {
            StatusCode = StatusCodes.Good,
            OutputArguments = new[] { Variant.From(true), Variant.From("JOB-42"), Variant.From((ArrayOf<int>)new[] { 1, 2 }) }
        };

        var response = await CallAsync(Request("Jobs", "StartJob"));

        Assert.NotNull(response);
        Assert.Equal(MethodCallResult.ServerStatus, response.Result);
        Assert.Equal(StatusCodes.Good.Code, response.StatusCode);
        Assert.Null(response.Reason);
        Assert.Equal("[true,\"JOB-42\",[1,2]]", new JsonArray([.. response.Outputs!.Select(o => o?.DeepClone())]).ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.3")]
    [Trait("Requirement", "SDS-CMP-140")]
    public async Task Output_argument_that_cannot_be_converted_is_returned_as_null()
    {
        _server.OnCall = _ => new CallMethodResult
        {
            StatusCode = StatusCodes.Good,
            OutputArguments = new[] { Variant.From(double.NaN), Variant.From(7) }
        };

        var response = await CallAsync(Request("Jobs", "StartJob"));

        Assert.Equal("[null,7]", new JsonArray([.. response.Outputs!.Select(o => o?.DeepClone())]).ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.4")]
    [Trait("Requirement", "SDS-CMP-78")]
    public async Task Bad_status_code_of_the_server_is_returned_with_result_server_status()
    {
        _server.OnCall = _ => new CallMethodResult { StatusCode = StatusCodes.BadInvalidState };

        var response = await CallAsync(Request("Jobs", "StartJob"));

        Assert.NotNull(response);
        Assert.Equal(MethodCallResult.ServerStatus, response.Result);
        Assert.Equal(StatusCodes.BadInvalidState.Code, response.StatusCode);
        Assert.Empty(response.Outputs!);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.2")]
    [Trait("Requirement", "SDS-CMP-74")]
    public async Task Scalar_inputs_are_converted_to_the_data_types_of_the_input_arguments()
    {
        _server.SetStartJobArguments(
            new Argument { Name = "Job", DataType = DataTypeIds.String, ValueRank = ValueRanks.Scalar },
            new Argument { Name = "Count", DataType = DataTypeIds.UInt16, ValueRank = ValueRanks.Scalar });

        await CallAsync(Request("Jobs", "StartJob", "[\"JOB-42\", 3]"));

        var inputs = Assert.Single(Assert.Single(_server.Calls)).InputArguments.Span.ToArray();
        Assert.Equal(2, inputs.Length);
        Assert.Equal("JOB-42", inputs[0].AsBoxedObject());
        Assert.Equal((ushort)3, inputs[1].AsBoxedObject());
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-74")]
    [Trait("Requirement", "SDS-CMP-85")]
    [InlineData("[\"JOB-42\"]")]
    [InlineData("[\"JOB-42\", 3, 4]")]
    [InlineData("[\"JOB-42\", 70000]")]
    [InlineData("[\"JOB-42\", \"three\"]")]
    [InlineData("[\"JOB-42\", [3]]")]
    public async Task Unconvertible_inputs_are_rejected_with_ConversionFailed_without_a_call(string inputs)
    {
        _server.SetStartJobArguments(
            new Argument { Name = "Job", DataType = DataTypeIds.String, ValueRank = ValueRanks.Scalar },
            new Argument { Name = "Count", DataType = DataTypeIds.UInt16, ValueRank = ValueRanks.Scalar });

        var reply = await CallAsync(Request("Jobs", "StartJob", inputs));

        Assert.NotNull(reply);
        Assert.Equal(MethodCallResult.Rejected, reply.Result);
        Assert.Equal(MethodCallRejectReason.ConversionFailed, reply.Reason);
        Assert.Null(reply.StatusCode);
        Assert.Null(reply.Outputs);
        Assert.Empty(_server.Calls);
    }

    private static readonly ProfileFacet JobsFacet = Euromap77Profile.Instance.Facets.Single(f => f.Uri == EuromapIds.JobsFacet);

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.1")]
    [Trait("Requirement", "FDS-CMP-10.5")]
    [Trait("Requirement", "SDS-CMP-99")]
    public async Task Method_of_a_missing_facet_is_rejected_FacetMissing_without_a_call()
    {
        var asked = new List<IReadOnlyList<(string? NamespaceUri, string Name)>>();

        var reply = await MethodCallHandler.CallAsync(_server.Views, _server.Attributes, _server, _server.NamespaceUris, _server.Converter,
            Request("Jobs", "StartJob"), objectPath =>
            {
                asked.Add(objectPath);
                return JobsFacet;
            }, CancellationToken.None);

        Assert.Equal(MethodCallResult.Rejected, reply.Result);
        Assert.Equal(MethodCallRejectReason.FacetMissing, reply.Reason);
        Assert.Empty(_server.Calls);
        Assert.Equal("Jobs", Assert.Single(Assert.Single(asked)).Name);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.1")]
    [Trait("Requirement", "FDS-CMP-10.4")]
    [Trait("Requirement", "FDS-CMP-10.5")]
    [Trait("Requirement", "SDS-CMP-99")]
    [Trait("Requirement", "SDS-CMP-102")]
    [Trait("Requirement", "SDS-CMP-227")]
    public async Task Request_needing_a_facet_the_session_lacks_is_replied_Rejected_FacetMissing_and_logged()
    {
        _connection.Missing = JobsFacet;
        await StartConnectedAsync();
        var replies = new ConcurrentQueue<MethodCallResponse>();

        _handler.Handle(Request("Jobs", "StartJob"), response =>
        {
            replies.Enqueue(response);
            return Task.CompletedTask;
        });

        await Eventually(() => !replies.IsEmpty);
        var reply = Assert.Single(replies);
        Assert.Equal(MethodCallResult.Rejected, reply.Result);
        Assert.Equal(MethodCallRejectReason.FacetMissing, reply.Reason);
        Assert.Empty(_server.Calls);
        var entry = Assert.Single(_log.Entries, e => e.Message.Contains(EuromapIds.JobsFacet, StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(FakeDeviceConfigurationProvider.ValidDevice().Name, entry.Message);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-10.1")]
    [Trait("Requirement", "SDS-CMP-99")]
    [Trait("Requirement", "SDS-CMP-227")]
    public async Task Request_whose_facet_the_session_lists_is_called()
    {
        await StartConnectedAsync();
        var replies = new ConcurrentQueue<MethodCallResponse>();

        _handler.Handle(Request("Jobs", "StartJob"), response =>
        {
            replies.Enqueue(response);
            return Task.CompletedTask;
        });

        await Eventually(() => !replies.IsEmpty);
        Assert.Equal(MethodCallResult.ServerStatus, Assert.Single(replies).Result);
        Assert.Single(_server.Calls);
        Assert.Equal("Jobs", Assert.Single(Assert.Single(_connection.FacetQueries)).Name);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-85")]
    public async Task Request_with_an_unconvertible_input_is_replied_Rejected_ConversionFailed()
    {
        _server.SetStartJobArguments(new Argument { Name = "Count", DataType = DataTypeIds.UInt16, ValueRank = ValueRanks.Scalar });
        await StartConnectedAsync();
        var replies = new ConcurrentQueue<MethodCallResponse>();

        _handler.Handle(Request("Jobs", "StartJob", "[-1]"), response =>
        {
            replies.Enqueue(response);
            return Task.CompletedTask;
        });

        await Eventually(() => !replies.IsEmpty);
        var reply = Assert.Single(replies);
        Assert.Equal(MethodCallResult.Rejected, reply.Result);
        Assert.Equal(MethodCallRejectReason.ConversionFailed, reply.Reason);
        Assert.Empty(_server.Calls);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.1")]
    [Trait("Requirement", "FDS-CMP-07.3")]
    [Trait("Requirement", "FDS-CMP-07.4")]
    [Trait("Requirement", "SDS-CMP-72")]
    [Trait("Requirement", "SDS-CMP-77")]
    [Trait("Requirement", "SDS-CMP-78")]
    public async Task Request_on_a_connected_device_is_called_on_the_session_and_replied_once()
    {
        _server.OnCall = _ => new CallMethodResult { StatusCode = StatusCodes.Good, OutputArguments = new[] { Variant.From(7) } };
        await StartConnectedAsync();
        var replies = new ConcurrentQueue<MethodCallResponse>();

        _handler.Handle(Request("Jobs", "StartJob"), response =>
        {
            replies.Enqueue(response);
            return Task.CompletedTask;
        });

        await Eventually(() => !replies.IsEmpty);
        var reply = Assert.Single(replies);
        Assert.Equal(MethodCallResult.ServerStatus, reply.Result);
        Assert.Equal(StatusCodes.Good.Code, reply.StatusCode);
        Assert.Equal(7, Assert.Single(reply.Outputs!)!.GetValue<long>());
        Assert.Single(_server.Calls);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.10")]
    [Trait("Requirement", "SDS-CMP-82")]
    public async Task Call_lost_with_the_connection_is_made_exactly_once_and_not_repeated()
    {
        _server.OnCall = _ => throw new ServiceResultException(StatusCodes.BadConnectionClosed);
        await StartConnectedAsync();
        var replies = new ConcurrentQueue<MethodCallResponse>();

        _handler.Handle(Request("Jobs", "StartJob"), response =>
        {
            replies.Enqueue(response);
            return Task.CompletedTask;
        });

        await _log.NextAsync(LogLevel.Error);
        Assert.Single(_server.Calls);
        Assert.Empty(replies);
    }

    private ConcurrentQueue<MethodCallResponse> Handle(MethodCallRequest request)
    {
        var replies = new ConcurrentQueue<MethodCallResponse>();
        _handler.Handle(request, response =>
        {
            replies.Enqueue(response);
            return Task.CompletedTask;
        });
        return replies;
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.8")]
    [Trait("Requirement", "SDS-CMP-80")]
    public async Task Failed_call_is_logged_and_replied_OutcomeUnknown_at_the_cutoff()
    {
        _server.OnCall = _ => throw new ServiceResultException(StatusCodes.BadConnectionClosed);
        await StartConnectedAsync();

        var replies = Handle(Request("Jobs", "StartJob"));
        await _log.NextAsync(LogLevel.Error);
        Assert.Empty(replies);

        _time.Advance(Cutoff);
        Assert.Equal(MethodCallResult.OutcomeUnknown, Assert.Single(replies).Result);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.5")]
    [Trait("Requirement", "FDS-CMP-07.8")]
    [Trait("Requirement", "SDS-CMP-79")]
    [Trait("Requirement", "SDS-CMP-80")]
    public async Task Server_answer_before_the_cutoff_is_the_only_reply()
    {
        await StartConnectedAsync();

        var replies = Handle(Request("Jobs", "StartJob"));
        await Eventually(() => !replies.IsEmpty);
        _time.Advance(Cutoff);

        var reply = Assert.Single(replies);
        Assert.Equal(MethodCallResult.ServerStatus, reply.Result);
        Assert.Equal(StatusCodes.Good.Code, reply.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.5")]
    [Trait("Requirement", "FDS-CMP-07.8")]
    [Trait("Requirement", "SDS-CMP-79")]
    [Trait("Requirement", "SDS-CMP-80")]
    public async Task Server_slower_than_the_cutoff_is_replied_OutcomeUnknown_4500_ms_after_receipt()
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.BeforeAnswer = () => answer.Task;
        await StartConnectedAsync();

        var replies = Handle(Request("Jobs", "StartJob"));
        await Eventually(() => !_server.Calls.IsEmpty);
        _time.Advance(Cutoff - TimeSpan.FromMilliseconds(1));
        Assert.Empty(replies);
        _time.Advance(TimeSpan.FromMilliseconds(1));

        var reply = Assert.Single(replies);
        Assert.Equal(new MethodCallResponse(MethodCallResult.OutcomeUnknown, null, null, null), reply);
        answer.SetResult();
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.8")]
    [Trait("Requirement", "SDS-CMP-80")]
    public async Task Server_answer_after_the_cutoff_sends_no_second_reply()
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.BeforeAnswer = () => answer.Task;
        await StartConnectedAsync();

        var replies = Handle(Request("Jobs", "StartJob"));
        await Eventually(() => !_server.Calls.IsEmpty);
        _time.Advance(Cutoff);
        var returned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.OnCall = _ =>
        {
            returned.SetResult();
            return new CallMethodResult { StatusCode = StatusCodes.Good };
        };
        answer.SetResult();
        await returned.Task;
        await Task.Delay(50);

        Assert.Equal(MethodCallResult.OutcomeUnknown, Assert.Single(replies).Result);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.14")]
    [Trait("Requirement", "SDS-CMP-143")]
    public async Task Server_answer_after_the_cutoff_is_logged_as_a_warning_identifying_the_call()
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.BeforeAnswer = () => answer.Task;
        _server.OnCall = _ => new CallMethodResult { StatusCode = StatusCodes.BadInvalidState };
        await StartConnectedAsync();

        var replies = Handle(Request("Jobs", "StartJob"));
        await Eventually(() => !_server.Calls.IsEmpty);
        _time.Advance(Cutoff);
        Assert.Equal(MethodCallResult.OutcomeUnknown, Assert.Single(replies).Result);
        answer.SetResult();
        await _log.NextAsync(LogLevel.Warning);

        Assert.Single(replies);
        var properties = Assert.Single(_log.Properties, p => p.Any(kv => kv.Key == "StatusCode"));
        Assert.Equal("PLC_1", properties.Single(kv => kv.Key == "DeviceName").Value);
        Assert.Equal("IMM_1", properties.Single(kv => kv.Key == "InterfaceName").Value);
        Assert.Equal("Jobs", properties.Single(kv => kv.Key == "ObjectPath").Value);
        Assert.Equal("StartJob", properties.Single(kv => kv.Key == "MethodName").Value);
        Assert.Contains("BadInvalidState", properties.Single(kv => kv.Key == "StatusCode").Value?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.14")]
    [Trait("Requirement", "SDS-CMP-143")]
    public async Task Call_failing_after_the_cutoff_logs_only_the_error()
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.BeforeAnswer = () => answer.Task;
        _server.OnCall = _ => throw new ServiceResultException(StatusCodes.BadConnectionClosed);
        await StartConnectedAsync();

        var replies = Handle(Request("Jobs", "StartJob"));
        await Eventually(() => !_server.Calls.IsEmpty);
        _time.Advance(Cutoff);
        answer.SetResult();
        await _log.NextAsync(LogLevel.Error);

        Assert.Equal(MethodCallResult.OutcomeUnknown, Assert.Single(replies).Result);
        Assert.Equal(0, _log.Count(LogLevel.Warning));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.6")]
    [Trait("Requirement", "SDS-CMP-81")]
    public void Request_while_the_device_is_not_Connected_is_rejected_NotConnected_without_a_call()
    {
        var replies = Handle(Request("Jobs", "StartJob"));

        Assert.Equal(new MethodCallResponse(MethodCallResult.Rejected, null, MethodCallRejectReason.NotConnected, null), Assert.Single(replies));
        _time.Advance(Cutoff);
        Assert.Single(replies);
        Assert.Empty(_server.Calls);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.11")]
    [Trait("Requirement", "SDS-CMP-84")]
    public async Task Unresolved_method_path_is_rejected_UnknownMethod_without_a_call()
    {
        Assert.Equal(new MethodCallResponse(MethodCallResult.Rejected, null, MethodCallRejectReason.UnknownMethod, null),
            await CallAsync(Request("Jobs", "NoSuchMethod")));
        Assert.Equal(MethodCallRejectReason.UnknownMethod, (await CallAsync(Request("NoSuchObject", "StartJob"))).Reason);
        Assert.Empty(_server.Calls);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.11")]
    [Trait("Requirement", "SDS-CMP-84")]
    public async Task Request_with_an_unresolved_method_path_is_replied_Rejected_UnknownMethod_once()
    {
        await StartConnectedAsync();

        var replies = Handle(Request("Jobs", "NoSuchMethod"));
        await Eventually(() => !replies.IsEmpty);
        _time.Advance(Cutoff);

        var reply = Assert.Single(replies);
        Assert.Equal(MethodCallResult.Rejected, reply.Result);
        Assert.Equal(MethodCallRejectReason.UnknownMethod, reply.Reason);
        Assert.Empty(_server.Calls);
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-07.11")]
    [Trait("Requirement", "SDS-CMP-84")]
    [InlineData("Jobs", "")]
    [InlineData("Jobs", null)]
    [InlineData("Jobs/", "StartJob")]
    [InlineData("A//B", "StartJob")]
    public async Task Request_with_a_malformed_method_path_is_replied_Rejected_UnknownMethod_at_once(string objectPath, string? methodName)
    {
        await StartConnectedAsync();

        var replies = Handle(Request(objectPath, methodName!));
        await Eventually(() => !replies.IsEmpty);
        _time.Advance(Cutoff);

        var reply = Assert.Single(replies);
        Assert.Equal(MethodCallResult.Rejected, reply.Result);
        Assert.Equal(MethodCallRejectReason.UnknownMethod, reply.Reason);
        Assert.Empty(_server.Calls);
        Assert.Equal(0, _log.Count(LogLevel.Error));
    }
}
