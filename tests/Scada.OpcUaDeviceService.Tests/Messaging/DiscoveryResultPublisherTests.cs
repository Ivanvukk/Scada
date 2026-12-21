using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opc.Ua;
using RabbitMQ.Client;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class DiscoveryResultPublisherTests
{
    private static readonly Guid DeviceId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private static readonly FacetSet BasicOnly = new([new ProfileFacet(EuromapIds.BasicFacet, Mandatory: true)]);

    private static readonly Dictionary<string, IReadOnlyList<string>> NoPlaceholders = new();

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
                new Dictionary<string, IReadOnlyList<string>> { [EuromapIds.InjectionUnits.Name] = ["TemperatureZone_1"] })
        ]);

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-EMAP-32")]
    [Trait("Requirement", "SDS-EMAP-101")]
    [Trait("Requirement", "SDS-EMAP-125")]
    public void Message_body_matches_the_ADR_0002_example_with_empty_analog_items()
    {
        var timestamp = new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc);

        var message = DiscoveryResultPublisher.CreateMessage(DeviceId, timestamp, AdrExampleResult(), []);
        var json = JsonNode.Parse(JsonSerializer.Serialize(message, MessageSerializer.Options));

        var expected = JsonNode.Parse("""
            {
              "deviceId": "0f8fad5b-d9cb-469f-a165-70867728950e",
              "timestamp": "2026-12-20T09:30:00Z",
              "facets": { "basic": true, "jobs": false, "productionDatasetManagement": false },
              "immInterfaces": [
                {
                  "name": "IMM_Acme_12345",
                  "machineInformation": { "manufacturer": "Acme", "model": "X200", "serialNumber": "12345" },
                  "moulds": ["Mould_1"],
                  "injectionUnits": ["InjectionUnit_1", "InjectionUnit_2"],
                  "powerUnits": ["PowerUnit_1"],
                  "temperatureZones": ["TemperatureZone_1"]
                }
              ],
              "analogItems": []
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, json), json!.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-EMAP-32")]
    [Trait("Requirement", "SDS-EMAP-101")]
    [Trait("Requirement", "SDS-EMAP-125")]
    public void Analog_item_body_matches_the_ADR_0002_example()
    {
        var item = new DiscoveredAnalogItem(DeviceId, new DiscoveredEngineeringUnits("°C", 4408652), new DiscoveredRange(0, 400));

        var json = JsonNode.Parse(JsonSerializer.Serialize(item, MessageSerializer.Options));

        var expected = JsonNode.Parse("""
            { "tagId": "0f8fad5b-d9cb-469f-a165-70867728950e", "engineeringUnits": { "displayName": "°C", "unitId": 4408652 }, "euRange": { "low": 0, "high": 400 } }
            """);
        Assert.True(JsonNode.DeepEquals(expected, json), json!.ToJsonString());
        Assert.Equal("""{"tagId":"0f8fad5b-d9cb-469f-a165-70867728950e","engineeringUnits":null,"euRange":null}""",
            JsonSerializer.Serialize(new DiscoveredAnalogItem(DeviceId, null, null), MessageSerializer.Options));
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-04.6")]
    [Trait("Requirement", "SDS-CMP-55")]
    public void Analog_items_handed_over_are_the_analogItems_of_the_message()
    {
        var item = new DiscoveredAnalogItem(DeviceId, new DiscoveredEngineeringUnits("°C", 4408652), null);

        var message = DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, AdrExampleResult(), [item]);
        var json = JsonNode.Parse(JsonSerializer.Serialize(message, MessageSerializer.Options))!["analogItems"];

        var expected = JsonNode.Parse("""
            [{ "tagId": "0f8fad5b-d9cb-469f-a165-70867728950e", "engineeringUnits": { "displayName": "°C", "unitId": 4408652 }, "euRange": null }]
            """);
        Assert.True(JsonNode.DeepEquals(expected, json), json!.ToJsonString());
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "FDS-EMAP-10.7")]
    [Trait("Requirement", "FDS-EMAP-10.8")]
    [Trait("Requirement", "SDS-EMAP-153")]
    public void The_three_facet_booleans_are_set_from_the_FacetSet()
    {
        var facets = new FacetSet([
            new ProfileFacet(EuromapIds.JobsFacet, Mandatory: false),
            new ProfileFacet(EuromapIds.ProductionDatasetManagementFacet, Mandatory: false)]);

        var message = DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, new DiscoveryResult(facets, []), []);

        Assert.Equal(new DiscoveredFacets(Basic: false, Jobs: true, ProductionDatasetManagement: true), message.Facets);
    }

    [Fact]
    [Trait("Requirement", "FDS-EMAP-03.13")]
    [Trait("Requirement", "SDS-EMAP-123")]
    public void Temperature_zones_of_injection_units_come_before_those_of_moulds()
    {
        var nested = new Dictionary<string, IReadOnlyList<string>>
        {
            [EuromapIds.Moulds.Name] = ["Mould_1/TemperatureZone_1"],
            [EuromapIds.InjectionUnits.Name] = ["InjectionUnit_1/TemperatureZone_1"]
        };
        var result = new DiscoveryResult(BasicOnly, [new InterfaceInfo(NodeId.Null, "IMM_1", new Dictionary<string, object?>(), NoPlaceholders, nested)]);

        var message = DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, result, []);

        Assert.Equal(["InjectionUnit_1/TemperatureZone_1", "Mould_1/TemperatureZone_1"], Assert.Single(message.ImmInterfaces).TemperatureZones);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.3")]
    [Trait("Requirement", "SDS-EMAP-32")]
    public void MachineInformation_members_are_named_by_BrowseName_in_camel_case_with_their_values()
    {
        var result = new DiscoveryResult(BasicOnly,
            [new InterfaceInfo(NodeId.Null, "IMM_1", new Dictionary<string, object?> { ["RevisionCounter"] = 3L, ["DeviceManual"] = null }, NoPlaceholders,
                NoPlaceholders)]);

        var json = JsonSerializer.Serialize(DiscoveryResultPublisher.CreateMessage(DeviceId, DateTime.UnixEpoch, result, []), MessageSerializer.Options);

        Assert.Contains("""
            "machineInformation":{"revisionCounter":3,"deviceManual":null}
            """.Trim(), json);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-03.8")]
    [Trait("Requirement", "SDS-CMP-41")]
    [Trait("Requirement", "SDS-EMAP-101")]
    public void Discovery_results_go_to_durable_topic_exchange_scada_device_discovery_with_routing_key_device_id()
    {
        Assert.Equal("scada.device-discovery", MessageContracts.DeviceDiscoveryExchange);
        Assert.Equal("topic", MessageContracts.DeviceDiscoveryExchangeType);
        Assert.True(MessageContracts.DeviceDiscoveryExchangeDurable);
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
        var publish = publisher.PublishAsync(DeviceId, AdrExampleResult(), [], CancellationToken.None);

        Assert.True(publish.IsCompletedSuccessfully);
        await publish;
        Assert.Equal(0, log.Count(LogLevel.Error));
    }
}
