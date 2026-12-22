using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opc.Ua;
using RabbitMQ.Client;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class DiscoveryResultPublisherTests
{
    private static readonly Guid DeviceId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private static readonly IReadOnlySet<string> BasicOnly = new HashSet<string> { EuromapIds.BasicFacet };

    private static readonly Dictionary<string, IReadOnlyList<string>> NoPlaceholders = new();

    // The body of ADR-0002 section 3, with ids for the "…" placeholders.
    private const string AdrExample = """
        {
          "deviceId": "0f8fad5b-d9cb-469f-a165-70867728950e",
          "timestamp": "2026-12-21T09:30:00.000Z",
          "profile": 1,
          "facets": ["http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Basic"],
          "interfaces": [
            {
              "name": "IMM_Acme_12345",
              "identification": { "manufacturer": "Acme", "model": "X200", "serialNumber": "12345" },
              "placeholders": {
                "Moulds": ["Mould_1"],
                "InjectionUnits": ["InjectionUnit_1", "InjectionUnit_2"],
                "PowerUnits": ["PowerUnit_1"]
              },
              "nestedPlaceholders": {
                "InjectionUnits": ["InjectionUnit_1/TemperatureZone_1"]
              },
              "variables": [
                { "component": "InjectionUnit_1/TemperatureZone_1", "name": "ActualTemperature", "address": "imm=IMM_Acme_12345/urn:acme#ActualTemperature", "dataType": "Double" }
              ]
            }
          ],
          "analogItems": [
            { "tagId": "7c9e6679-7425-40de-944b-e07fc1f90ae7", "engineeringUnits": { "displayName": "°C", "unitId": 4408652 }, "euRange": { "low": 0, "high": 400 } }
          ]
        }
        """;

    private static readonly DateTime AdrTimestamp = new(2026, 12, 21, 9, 30, 0, DateTimeKind.Utc);

    private static readonly AnalogItem AdrAnalogItem = new(Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7"), ("°C", 4408652), (0, 400));

    private static DiscoveryResult AdrExampleResult() => new(
        BasicOnly,
        [
            new InterfaceInfo(
                new NodeId("IMM_Acme_12345", 5),
                "IMM_Acme_12345",
                new Dictionary<string, object?> { ["Manufacturer"] = "Acme", ["Model"] = "X200", ["SerialNumber"] = "12345" },
                new Dictionary<string, IReadOnlyList<string>>
                {
                    [EuromapIds.Moulds.Name] = ["Mould_1"],
                    [EuromapIds.InjectionUnits.Name] = ["InjectionUnit_1", "InjectionUnit_2"],
                    [EuromapIds.PowerUnits.Name] = ["PowerUnit_1"]
                },
                new Dictionary<string, IReadOnlyList<string>> { [EuromapIds.InjectionUnits.Name] = ["InjectionUnit_1/TemperatureZone_1"] })
            {
                Variables = [new VariableInfo("InjectionUnit_1/TemperatureZone_1", "ActualTemperature", "imm=IMM_Acme_12345/urn:acme#ActualTemperature", "Double")]
            }
        ]);

    /// <summary>The ADR example with the timestamp as System.Text.Json writes it (no zero fraction), for an exact comparison.</summary>
    private static JsonNode AdrExampleAsWritten()
    {
        var expected = JsonNode.Parse(AdrExample)!;
        expected["timestamp"] = JsonSerializer.SerializeToNode(AdrTimestamp, MessageSerializer.Options);
        return expected;
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "FDS-CMP-03.10")]
    [Trait("Requirement", "FDS-CMP-11.1")]
    [Trait("Requirement", "SDS-CMP-120")]
    [Trait("Requirement", "SDS-CMP-121")]
    [Trait("Requirement", "SDS-CMP-122")]
    [Trait("Requirement", "SDS-CMP-123")]
    [Trait("Requirement", "SDS-CMP-124")]
    [Trait("Requirement", "SDS-OPC-375")]
    [Trait("Requirement", "FDS-CMP-03.13")]
    [Trait("Requirement", "FDS-CMP-03.14")]
    [Trait("Requirement", "SDS-CMP-162")]
    [Trait("Requirement", "SDS-CMP-164")]
    public void Message_built_from_the_discovery_result_serialises_to_the_ADR_0002_example()
    {
        var message = DiscoveryResultPublisher.CreateMessage(DeviceId, AdrTimestamp, InterfaceProfile.Euromap77, AdrExampleResult(), [AdrAnalogItem]);
        var json = JsonNode.Parse(JsonSerializer.Serialize(message, MessageSerializer.Options));

        Assert.True(JsonNode.DeepEquals(AdrExampleAsWritten(), json), json!.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-120")]
    [Trait("Requirement", "SDS-CMP-121")]
    [Trait("Requirement", "SDS-CMP-122")]
    [Trait("Requirement", "SDS-CMP-123")]
    public void ADR_0002_example_deserialises_and_serialises_back_unchanged()
    {
        var message = JsonSerializer.Deserialize<DiscoveryResultMessage>(AdrExample, MessageSerializer.Options)!;

        Assert.Equal(InterfaceProfile.Euromap77, message.Profile);
        Assert.Equal(AdrTimestamp, message.Timestamp.ToUniversalTime());
        Assert.Equal(["InjectionUnit_1", "InjectionUnit_2"], Assert.Single(message.Interfaces).Placeholders["InjectionUnits"]);
        var json = JsonNode.Parse(JsonSerializer.Serialize(message with { Timestamp = AdrTimestamp }, MessageSerializer.Options));
        Assert.True(JsonNode.DeepEquals(AdrExampleAsWritten(), json), json!.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-123")]
    public void Analog_item_without_units_or_range_writes_null_members()
    {
        Assert.Equal("""{"tagId":"0f8fad5b-d9cb-469f-a165-70867728950e","engineeringUnits":null,"euRange":null}""",
            JsonSerializer.Serialize(new DiscoveredAnalogItem(DeviceId, null, null), MessageSerializer.Options));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    [Trait("Requirement", "SDS-OPC-375")]
    public void Analog_items_handed_over_are_the_analogItems_of_the_message()
    {
        var item = new AnalogItem(DeviceId, ("°C", 4408652), null);

        var message = DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, InterfaceProfile.Euromap77, AdrExampleResult(), [item]);
        var json = JsonNode.Parse(JsonSerializer.Serialize(message, MessageSerializer.Options))!["analogItems"];

        var expected = JsonNode.Parse("""
            [{ "tagId": "0f8fad5b-d9cb-469f-a165-70867728950e", "engineeringUnits": { "displayName": "°C", "unitId": 4408652 }, "euRange": null }]
            """);
        Assert.True(JsonNode.DeepEquals(expected, json), json!.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.5")]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-121")]
    [Trait("Requirement", "SDS-CMP-124")]
    public void Facets_are_the_URIs_of_the_facet_set()
    {
        var facets = new HashSet<string> { EuromapIds.JobsFacet, EuromapIds.ProductionDatasetManagementFacet };

        var message = DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, InterfaceProfile.Euromap77, new DiscoveryResult(facets, []), []);

        Assert.Equal(facets.Order(), message.Facets.Order());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "FDS-CMP-03.10")]
    [Trait("Requirement", "SDS-CMP-122")]
    [Trait("Requirement", "SDS-CMP-124")]
    public void Placeholders_of_any_container_are_passed_on_under_its_BrowseName_as_written()
    {
        var placeholders = new Dictionary<string, IReadOnlyList<string>> { ["Some_Container"] = ["A_1"], ["EmptyContainer"] = [] };
        var nested = new Dictionary<string, IReadOnlyList<string>> { ["Some_Container"] = ["A_1/Child_1"] };
        var result = new DiscoveryResult(BasicOnly, [new InterfaceInfo(NodeId.Null, "Interface_1", new Dictionary<string, object?>(), placeholders, nested)]);

        var json = JsonSerializer.Serialize(DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, InterfaceProfile.Euromap77, result, []),
            MessageSerializer.Options);

        Assert.Contains("""
            "placeholders":{"Some_Container":["A_1"],"EmptyContainer":[]},"nestedPlaceholders":{"Some_Container":["A_1/Child_1"]}
            """.Trim(), json);
    }

    [Theory]
    [Trait("Requirement", "FDS-CMP-11.1")]
    [Trait("Requirement", "SDS-CMP-121")]
    [InlineData(InterfaceProfile.None, 0)]
    [InlineData(InterfaceProfile.Euromap77, 1)]
    public void Profile_is_written_as_its_integer_value(InterfaceProfile profile, int expected)
    {
        var message = DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, profile, new DiscoveryResult(BasicOnly, []), []);

        var json = JsonNode.Parse(JsonSerializer.Serialize(message, MessageSerializer.Options))!;

        Assert.Equal(expected, json["profile"]!.GetValue<int>());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.3")]
    [Trait("Requirement", "SDS-CMP-120")]
    [Trait("Requirement", "SDS-CMP-124")]
    public void Identification_members_are_named_by_BrowseName_in_camel_case_with_their_values()
    {
        var result = new DiscoveryResult(BasicOnly,
            [new InterfaceInfo(NodeId.Null, "IMM_1", new Dictionary<string, object?> { ["RevisionCounter"] = 3L, ["DeviceManual"] = null }, NoPlaceholders,
                NoPlaceholders)]);

        var json = JsonSerializer.Serialize(DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, InterfaceProfile.Euromap77, result, []),
            MessageSerializer.Options);

        Assert.Contains("""
            "identification":{"revisionCounter":3,"deviceManual":null}
            """.Trim(), json);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-41")]
    [Trait("Requirement", "SDS-CMP-120")]
    public void Discovery_results_go_to_durable_topic_exchange_scada_device_discovery_with_routing_key_device_id()
    {
        Assert.Equal("scada.device-discovery", BrokerContracts.DeviceDiscoveryExchange);
        Assert.Equal("topic", BrokerContracts.DeviceDiscoveryExchangeType);
        Assert.True(BrokerContracts.DeviceDiscoveryExchangeDurable);
        Assert.Equal("device.0f8fad5b-d9cb-469f-a165-70867728950e", MessageContracts.DeviceDiscoveryRoutingKey(DeviceId));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.9")]
    [Trait("Requirement", "SDS-CMP-43")]
    public void Discovery_results_are_published_transient_with_delivery_mode_1()
    {
        // The publisher sends every message with these properties, as the tag value publisher does.
        var properties = MessageContracts.TransientJson(DateTimeOffset.UnixEpoch);

        Assert.Equal(DeliveryModes.Transient, properties.DeliveryMode);
        Assert.Equal(1, (int)properties.DeliveryMode);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.9")]
    [Trait("Requirement", "SDS-CMP-43")]
    public async Task Discovery_result_is_dropped_without_error_while_the_broker_connection_is_not_open()
    {
        var log = new ListLogger<DiscoveryResultPublisher>();
        using var publisher = new DiscoveryResultPublisher(Options.Create(new RabbitMqOptions()), TimeProvider.System, log);

        // No broker connection was ever opened: the result is dropped, not published, kept, or thrown.
        var publish = publisher.PublishAsync(DeviceId, InterfaceProfile.Euromap77, AdrExampleResult(), [], CancellationToken.None);

        Assert.True(publish.IsCompletedSuccessfully);
        await publish;
        Assert.Equal(0, log.Count(LogLevel.Error));
    }
}
