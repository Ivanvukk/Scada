using System.Text.Json;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class WriteContractsTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "SDS-OPC-106")]
    public void Write_queue_is_the_device_queue_followed_by_write()
    {
        var deviceId = Guid.Parse("5b0c3a52-1f0e-4a52-9b8e-2d6f0f6a1c11");

        Assert.Equal("scada.device.5b0c3a52-1f0e-4a52-9b8e-2d6f0f6a1c11.write", MessageContracts.WriteQueue(deviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "SDS-OPC-282")]
    public void Write_queue_is_declared_non_durable_and_exclusive_as_RabbitMQ_4_requires()
    {
        Assert.False(MessageContracts.WriteQueueDurable);
        Assert.True(MessageContracts.WriteQueueExclusive);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "SDS-OPC-106")]
    [Trait("Requirement", "SDS-OPC-97")]
    public void Write_request_body_of_the_contract_is_read()
    {
        var request = JsonSerializer.Deserialize<WriteValueRequest>(
            """{ "tagId": "5b0c3a52-1f0e-4a52-9b8e-2d6f0f6a1c11", "value": 42, "requestTimestamp": "2026-12-14T09:30:00.000Z" }""",
            MessageSerializer.Options)!;

        Assert.Equal(Guid.Parse("5b0c3a52-1f0e-4a52-9b8e-2d6f0f6a1c11"), request.TagId);
        Assert.Equal(42, request.Value.GetInt32());
        Assert.Equal(new DateTime(2026, 12, 14, 9, 30, 0, DateTimeKind.Utc), request.RequestTimestamp);
        Assert.Equal(DateTimeKind.Utc, request.RequestTimestamp.Kind);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "SDS-OPC-97")]
    [Trait("Requirement", "SDS-OPC-118")]
    public void Reply_bodies_carry_result_status_code_and_reason_as_integers()
    {
        static string Body(WriteValueResponse response) => JsonSerializer.Serialize(response, MessageSerializer.Options);

        Assert.Equal("""{"result":0,"statusCode":0,"reason":null}""", Body(WriteValueResponse.ServerStatus(0)));
        Assert.Equal("""{"result":1,"statusCode":null,"reason":7}""", Body(WriteValueResponse.Rejected(WriteRejectReason.OutOfRange)));
        Assert.Equal("""{"result":2,"statusCode":null,"reason":null}""", Body(WriteValueResponse.OutcomeUnknown));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "FDS-OPC-16.18")]
    [Trait("Requirement", "SDS-OPC-118")]
    [Trait("Requirement", "SDS-OPC-223")]
    public void Outcome_unknown_is_a_result_of_its_own_never_a_reason()
    {
        Assert.Equal([0, 1, 2], Enum.GetValues<WriteResult>().Select(r => (int)r));
        Assert.Equal(WriteResult.OutcomeUnknown, WriteValueResponse.OutcomeUnknown.Result);
        Assert.Null(WriteValueResponse.OutcomeUnknown.Reason);
        Assert.Null(WriteValueResponse.OutcomeUnknown.StatusCode);
        Assert.DoesNotContain("OutcomeUnknown", Enum.GetNames<WriteRejectReason>());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.15")]
    [Trait("Requirement", "SDS-OPC-275")]
    public void Rejection_reasons_keep_their_wire_numbers()
    {
        Assert.Equal(
            ["UnknownTag", "TagDisabled", "InputTag", "ReadOnly", "NotConnected", "RequestTooOld", "ConversionFailed", "OutOfRange", "Timeout"],
            Enum.GetNames<WriteRejectReason>());
        Assert.Equal(Enumerable.Range(0, 9), Enum.GetValues<WriteRejectReason>().Select(r => (int)r));
    }
}
