using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class MethodCallContractTests
{
    [Fact]
    [Trait("Requirement", "FDS-CMP-07.9")]
    [Trait("Requirement", "SDS-CMP-70")]
    public void Call_queue_is_scada_device_id_call_non_durable_and_exclusive()
    {
        var deviceId = Guid.Parse("0b6f3c1e-0000-4000-8000-000000000001");

        Assert.Equal("scada.device.0b6f3c1e-0000-4000-8000-000000000001.call", MessageContracts.CallQueue(deviceId));
        Assert.False(MessageContracts.CallQueueDurable);
        Assert.True(MessageContracts.CallQueueExclusive);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.5")]
    [Trait("Requirement", "FDS-CMP-07.8")]
    [Trait("Requirement", "SDS-CMP-83")]
    public void Method_call_result_has_the_wire_numbers_of_adr_0002()
    {
        Assert.Equal([0, 1, 2], Enum.GetValues<MethodCallResult>().Select(r => (int)r));
        Assert.Equal(["ServerStatus", "Rejected", "OutcomeUnknown"], Enum.GetNames<MethodCallResult>());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.6")]
    [Trait("Requirement", "FDS-CMP-07.11")]
    [Trait("Requirement", "FDS-CMP-07.12")]
    [Trait("Requirement", "SDS-CMP-83")]
    [Trait("Requirement", "FDS-CMP-10.5")]
    [Trait("Requirement", "SDS-CMP-86")]
    [Trait("Requirement", "SDS-EMAP-100")]
    public void Reject_reasons_have_the_wire_numbers_of_adr_0002()
    {
        Assert.Equal(0, (int)MethodCallRejectReason.NotConnected);
        Assert.Equal(1, (int)MethodCallRejectReason.FacetMissing);
        Assert.Equal(2, (int)MethodCallRejectReason.UnknownMethod);
        Assert.Equal(3, (int)MethodCallRejectReason.ConversionFailed);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.9")]
    [Trait("Requirement", "FDS-CMP-07.13")]
    [Trait("Requirement", "SDS-CMP-73")]
    public void Request_body_of_adr_0002_names_object_path_and_method_name()
    {
        const string json = """{ "interfaceName": "IMM_Acme_12345", "objectPath": "Jobs", "methodName": "StartJob", "inputs": ["JOB-42", 3], "requestTimestamp": "2026-12-21T09:30:00.000Z" }""";

        var request = JsonSerializer.Deserialize<MethodCallRequest>(json, MessageSerializer.Options)!;

        Assert.Equal("IMM_Acme_12345", request.InterfaceName);
        Assert.Equal("Jobs", request.ObjectPath);
        Assert.Equal("StartJob", request.MethodName);
        Assert.Equal(2, request.Inputs!.Count);
        Assert.Equal(new DateTime(2026, 12, 21, 9, 30, 0, DateTimeKind.Utc), request.RequestTimestamp.ToUniversalTime());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-07.3")]
    [Trait("Requirement", "FDS-CMP-07.4")]
    [Trait("Requirement", "SDS-CMP-77")]
    [Trait("Requirement", "SDS-CMP-78")]
    public void Server_status_reply_serializes_as_the_body_of_adr_0002()
    {
        var response = MethodCallResponse.ServerStatus(0, [JsonValue.Create(true)]);

        var json = JsonSerializer.Serialize(response, MessageSerializer.Options);

        Assert.Equal("""{"result":0,"statusCode":0,"reason":null,"outputs":[true]}""", json);
    }
}
