using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.ManagementService.Messaging;

namespace Scada.ManagementService.Tests.Messaging;

public sealed class MethodCallContractTests
{
    [Fact]
    [Trait("Requirement", "FDS-JOB-06.6")]
    [Trait("Requirement", "SDS-JOB-47")]
    [Trait("Requirement", "SDS-JOB-104")]
    public void Call_queue_is_scada_device_id_call()
    {
        var deviceId = Guid.Parse("0b6f3c1e-0000-4000-8000-000000000001");

        Assert.Equal("scada.device.0b6f3c1e-0000-4000-8000-000000000001.call", MethodCallContract.CallQueue(deviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-06.6")]
    [Trait("Requirement", "SDS-JOB-46")]
    [Trait("Requirement", "SDS-JOB-47")]
    [Trait("Requirement", "SDS-JOB-104")]
    public void Request_serializes_with_the_member_names_of_adr_0002()
    {
        var request = new MethodCallRequest(
            "IMM_Acme_12345", "Jobs", "StartJob", [JsonValue.Create("JOB-42"), JsonValue.Create(3)],
            new DateTime(2026, 12, 21, 9, 30, 0, DateTimeKind.Utc));

        var json = JsonSerializer.SerializeToNode(request, MethodCallContract.SerializerOptions)!.AsObject();

        Assert.Equal(["interfaceName", "objectPath", "methodName", "inputs", "requestTimestamp"], json.Select(p => p.Key));
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{ "interfaceName": "IMM_Acme_12345", "objectPath": "Jobs", "methodName": "StartJob", "inputs": ["JOB-42", 3], "requestTimestamp": "2026-12-21T09:30:00Z" }"""),
            json));
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-06.6")]
    [Trait("Requirement", "SDS-JOB-46")]
    [Trait("Requirement", "SDS-JOB-47")]
    [Trait("Requirement", "SDS-JOB-104")]
    public void Response_example_of_adr_0002_deserializes()
    {
        const string json = """{ "result": 0, "statusCode": 0, "reason": null, "outputs": [true] }""";

        var response = JsonSerializer.Deserialize<MethodCallResponse>(json, MethodCallContract.SerializerOptions)!;

        Assert.Equal(MethodCallResult.ServerStatus, response.Result);
        Assert.Equal(0u, response.StatusCode);
        Assert.Null(response.Reason);
        Assert.True(response.Outputs![0]!.GetValue<bool>());
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-06.6")]
    [Trait("Requirement", "SDS-JOB-46")]
    [Trait("Requirement", "SDS-JOB-47")]
    [Trait("Requirement", "SDS-JOB-104")]
    public void Rejected_reply_carries_the_reason_as_its_integer()
    {
        var response = JsonSerializer.Deserialize<MethodCallResponse>(
            """{ "result": 1, "statusCode": null, "reason": 3, "outputs": null }""", MethodCallContract.SerializerOptions)!;

        Assert.Equal(MethodCallResult.Rejected, response.Result);
        Assert.Equal(MethodCallRejectReason.ConversionFailed, response.Reason);
    }

    [Fact]
    [Trait("Requirement", "FDS-JOB-06.6")]
    [Trait("Requirement", "SDS-JOB-46")]
    [Trait("Requirement", "SDS-JOB-104")]
    public void Enums_have_the_wire_numbers_of_adr_0002()
    {
        Assert.Equal([0, 1, 2], Enum.GetValues<MethodCallResult>().Select(r => (int)r));
        Assert.Equal(["ServerStatus", "Rejected", "OutcomeUnknown"], Enum.GetNames<MethodCallResult>());
        Assert.Equal([0, 1, 2, 3], Enum.GetValues<MethodCallRejectReason>().Select(r => (int)r));
        Assert.Equal(["NotConnected", "FacetMissing", "UnknownMethod", "ConversionFailed"], Enum.GetNames<MethodCallRejectReason>());
    }
}
