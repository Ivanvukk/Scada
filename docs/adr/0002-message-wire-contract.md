# ADR-0002: Message wire contract between device services and the other services

- **Status:** Accepted
- **Date:** 2026-12-14
- **Decided by:** @ivu
- **Applies to:** every service that sends or receives the messages below: device services (first: `Scada.OpcUaDeviceService`), TagService, HistorianService, AlarmService, and ManagementService.
- **Follows:** [ADR-0001](0001-rabbitmq-client-library.md), which chose the client library and made the wire contract library-neutral.

## Context

ADR-0001 left the concrete names and message bodies to a follow-up ADR. Until now they are only `[PROPOSED]` in the OPC UA device SDS (`opc-ua-device.sds.md`, open question Q-14). Several services must use exactly the same names, fields, and enum numbers, and some of them may use another client library (ADR-0001, *Scope*). Without one shared record, every service would copy the contract from one service's design, and a change in that design would silently break the others.

Two features wait on this contract: the device state message (FDS-OPC-18.2, 18.3), which AlarmService needs to raise the configuration-error alarm (URS-DAQ-09), and loading the configuration from ManagementService (FDS-OPC-01.2).

## Decision

### 1. General rules

1. Bodies are UTF-8 JSON with content type `application/json` (ADR-0001).
2. Field names are camelCase. Readers ignore fields they do not know.
3. **Every enum is sent as its integer value**, never as text (owner decision 2026-12-10). The numbers in section 4 are part of the contract and never change. New values are only appended. A reader that receives an unknown number treats it as unknown and does not fail.
4. Timestamps are ISO 8601 in UTC with a `Z` suffix, for example `2026-12-14T09:30:00.125Z`.
5. Ids (`tagId`, `deviceId`) are GUIDs in their standard text form.
6. AMQP properties used: `content-type`, `message-id`, `timestamp`, and, for request and reply, `correlation-id` and `reply-to`. Command messages also set `type` to the message name of section 3.
7. A change that removes or renames a field, changes a field's type, or renumbers an enum value is breaking. It needs a new ADR.

### 2. Exchanges and queues

**`scada.tag-values`**: tag values from device services

- Kind: topic exchange, durable.
- Declared by: the publishing device service.
- Routing key: `tag.{tagId}`.
- Messages: `TagValueChanged`.
- Readers: TagService, HistorianService, and AlarmService. Each binds its own queue.
- Delivery: transient (delivery mode 1). Messages are kept in memory only.
- Reader queues: classic queues, never quorum queues, because quorum queues write every message to disk.

**`scada.device-state`**: device state and heartbeat

- Kind: topic exchange, durable.
- Declared by: the publishing device service.
- Routing key: `device.{deviceId}`.
- Messages: `DeviceStateMessage`.
- Readers: AlarmService, ManagementService, and the component that watches for silent services.
- Delivery: transient (delivery mode 1). The next message, at most 1 s later, replaces a lost one.

**`scada.device.{deviceId}`**: commands to one device service

- Kind: queue, durable.
- Declared by: the device service it belongs to.
- Sent through: the default exchange.
- Messages: `DeviceConfigurationChanged`, `TagConfigurationChanged`, `StartDevice`, `StopDevice`.
- Reader: that device service only.

**`scada.device.{deviceId}.write`**: write requests to one device service

- Kind: queue, non-durable and exclusive (amendment 9).
- Declared by: the device service it belongs to.
- Sent through: the default exchange.
- Messages: `WriteValueRequest`. The reply, `WriteValueResponse`, goes to the request's `reply-to`.
- Reader: that device service only.

**`scada.device-discovery`**: discovery results from device services with an interface profile other than None (amendments 10 and 11)

- Kind: topic exchange, durable.
- Declared by: the publishing device service.
- Routing key: `device.{deviceId}`.
- Messages: `DiscoveryResultMessage`.
- Reader: ManagementService, through its queue `scada.management.device-discovery`: non-durable, auto-delete, exclusive, bound with `device.*` (amendment 14).
- Delivery: transient (delivery mode 1). A message is dropped while the broker is unavailable (FDS-CMP-03.9). The next discovery, at the next session or model change, sends a new one.

**`scada.device-events`**: events and conditions from device services with an interface profile other than None (amendment 12)

> **Removed by amendment 15 ([ADR-0004](0004-event-store-and-event-sourced-alarms.md)):** device services write events and alarm events to their databases instead. Kept here as history.

- Kind: topic exchange, durable.
- Declared by: the publishing device service.
- Routing key: `device.{deviceId}`.
- Messages: `EventMessage`.
- Reader: none yet. A separate listener stores events later (FDS-EMAP Q-07).
- Delivery: transient (delivery mode 1). A message is dropped while the broker is unavailable (FDS-CMP-05.7), as tag values are.

**`scada.device.{deviceId}.call`**: method call requests to one device service (amendment 13)

- Kind: queue, non-durable and exclusive.
- Declared by: the device service it belongs to.
- Sent through: the default exchange.
- Messages: `MethodCallRequest`. The reply, `MethodCallResponse`, goes to the request's `reply-to`.
- Reader: that device service only.

A write is never repeated (FDS-OPC-16.12, ADR-0001): the device service acknowledges a write request on receipt, before it writes, so the broker never redelivers it. A method call is handled the same way (FDS-CMP-07.10).

Why tag values and device state are transient: only the current value matters, and nothing is buffered while the broker is down (FDS-OPC-15.8). A value kept on disk across a broker restart would be stale when it arrives. Writing about 10,000 messages per second to disk (FDS-OPC-22.6) would also make the broker's disk the bottleneck and endanger the 100 ms publish limit (FDS-OPC-22.4). The exchanges stay durable: that keeps only their definition and bindings across a restart and costs nothing per message.

### 3. Message bodies

**`TagValueChanged`** on `scada.tag-values`: one value of one tag.

```json
{ "tagId": "…", "value": 12.5, "quality": 0, "timestamp": "2026-12-14T09:30:00.125Z" }
```

`value` is a JSON number, boolean, or string, or `null` when `quality` is Bad (SDS Q-10). A scaled value is a number (SDS Q-13).

An array value is a JSON array and a structure value is a JSON object (amended 2026-12-16, see point 8 below).

**`DeviceStateMessage`** on `scada.device-state`: sent on every state change and at least every 1 s as a heartbeat (FDS-OPC-18.2, 18.3).

`configurationOutdated` is `true` while the device keeps reading with an older configuration because loading a changed one failed (FDS-OPC-05.9). AlarmService raises an alarm for the device while it is `true` (URS-DAQ-11). Added 2026-12-14 by the owner, as an additive change under rule 1.2.

```json
{ "deviceId": "…", "state": 2, "configurationOutdated": false, "timestamp": "2026-12-14T09:30:00.000Z" }
```

**Commands** on `scada.device.{deviceId}`, from ManagementService. The `type` property names the message. The bodies carry no configuration. The device service loads the current configuration over HTTPS (section 5), so ManagementService stays the only source of configuration.

```json
{ "deviceId": "…" }
```

**`DiscoveryResultMessage`** on `scada.device-discovery`: sent after each completed discovery (FDS-CMP-03.8). Each message carries the complete result for the device, so a reader replaces the previous one. The body is the same for every companion profile (amendment 11, replacing the body of amendment 10).

```json
{
  "deviceId": "…",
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
        { "component": "InjectionUnit_1/TemperatureZone_1", "name": "ActualTemperature", "address": "imm=IMM_Acme_12345/…", "dataType": "Double" }
      ]
    }
  ],
  "analogItems": [
    { "tagId": "…", "engineeringUnits": { "displayName": "°C", "unitId": 4408652 }, "euRange": { "low": 0, "high": 400 } }
  ]
}
```

- `profile` is the interface profile of the device (section 4).
- `timestamp` is ISO 8601 UTC. The fraction of a second is optional, so a reader accepts both `09:30:00Z` and `09:30:00.000Z` (owner decision 2026-12-21).
- `facets` has no defined order, so a reader checks whether a URI is in the list (owner decision 2026-12-21).
- `variables` lists the standard variables the server provides (FDS-CMP-03.13, amendment 14). `component` is the Interface name, an instance name, or `<instance>/<nested>`. `name` is the browse path below the component, `/`-separated. `address` is a ready Tag address. `dataType` is a string: an OPC UA built-in type name, `Enumeration`, `Structure`, or `Array`.
- `facets` lists the facet profile URIs of the companion profile that the server lists in its ServerProfileArray.
- `identification` has one field per property of the identification object of the profile (MachineInformation for EUROMAP 77) that the server provides, named by its BrowseName in camelCase, with the value as in `TagValueChanged`.
- `placeholders` has one key per container of the profile, the container BrowseName as written, holding the BrowseNames of the present instances (FDS-CMP-03.10). A container with no present instance has an empty list.
- `nestedPlaceholders` has one key per container whose instances hold a nested container, holding each nested instance as the instance BrowseName and the nested BrowseName joined by `/` (owner decision 2026-12-20). For EUROMAP 77 these are the temperature zones.
- `analogItems` lists each active tag whose node is an analog item, with its EngineeringUnits and EURange. `engineeringUnits` or `euRange` is `null` when the server does not provide it.

**`EventMessage`** on `scada.device-events`: one event or condition received from an Interface (FDS-CMP-05.3, 05.4, 06.2, amendment 12).

> **Removed by amendment 15 ([ADR-0004](0004-event-store-and-event-sourced-alarms.md)):** device services write events and alarm events to their databases instead. Kept here as history.

```json
{
  "deviceId": "…",
  "interfaceName": "IMM_Acme_12345",
  "eventId": "AAECAwQFBgcICQoLDA0ODw==",
  "eventType": "nsu=http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/;i=…",
  "eventTypeName": "LogbookEventType",
  "time": "2026-12-21T09:30:00.125Z",
  "severity": 500,
  "message": "Mould changed",
  "sourceName": "IMM_Acme_12345",
  "conditionId": null
}
```

- `eventId` is the OPC UA EventId as base64.
- `eventType` is the NodeId of the event type in `nsu=` form, and `eventTypeName` its BrowseName.
- `time` is ISO 8601 UTC, and `severity` is the OPC UA severity from 1 to 1000.
- `message` is the text of the event message, and `sourceName` the SourceName field. Either is `null` when the server sends none.
- `conditionId` is the NodeId of the condition instance in `nsu=` form for a Condition, and `null` for any other event.

**`WriteValueRequest`** on `scada.device.{deviceId}.write`, from TagService:

```json
{ "tagId": "…", "value": 42, "requestTimestamp": "2026-12-14T09:30:00.000Z" }
```

**`WriteValueResponse`** to `reply-to`, with the request's `correlation-id`, within the reply deadline of 5000 ms (FDS-OPC-16.15):

```json
{ "result": 0, "statusCode": 0, "reason": null }
```

`statusCode` is the OPC UA status code from the server when `result` is ServerStatus. Otherwise it is `null`. `reason` is set only when `result` is Rejected.

**`MethodCallRequest`** on `scada.device.{deviceId}.call`, from TagService (FDS-CMP-07.9, amendment 13) and from the JobService (amendment 16, proposed):

```json
{ "interfaceName": "IMM_Acme_12345", "objectPath": "Jobs", "methodName": "StartJob", "inputs": ["JOB-42", 3], "requestTimestamp": "2026-12-21T09:30:00.000Z" }
```

- `objectPath` is the browse path of the object under the Interface, `/`-separated, and empty for the Interface itself. `methodName` is the BrowseName of the method.
- `inputs` holds one JSON value per input argument, in order, in the shapes the service publishes (FDS-CMP-07.2).
- `requestTimestamp` is informational and not checked in phase 3.

**`MethodCallResponse`** to `reply-to`, with the request's `correlation-id`, within the reply deadline of 5000 ms (FDS-CMP-07.5):

```json
{ "result": 0, "statusCode": 0, "reason": null, "outputs": [true] }
```

`statusCode` and `outputs` are set only when `result` is ServerStatus, otherwise they are `null`. `reason` is set only when `result` is Rejected.

### 4. Enum values on the wire

- **`Quality`:** Good 0, Bad 1, Uncertain 2.
- **`DeviceState`:** Stopped 0, Connecting 1, Connected 2, Reconnecting 3, Faulted 4, Misconfigured 5.

Value 3 (Reconnecting) is reserved and no longer sent (amended 2026-12-16, see point 7 below).
- **`WriteResult`:** ServerStatus 0, Rejected 1, OutcomeUnknown 2.
- **`MethodCallResult`:** ServerStatus 0, Rejected 1, OutcomeUnknown 2 (amendment 13).
- **`MethodCallRejectReason`:** NotConnected 0, FacetMissing 1 (reserved, phase 4), UnknownMethod 2, ConversionFailed 3 (amendment 13).
- **`InterfaceProfile`:** None 0, Euromap77 1 (amendment 11). A new profile gets the next number.
- **`WriteRejectReason`:** UnknownTag 0, TagDisabled 1, InputTag 2, ReadOnly 3, NotConnected 4, RequestTooOld 5, ConversionFailed 6, OutOfRange 7, Timeout 8.

`OutcomeUnknown` is a result, never a rejection reason (SDS-OPC-223). If SDS Q-12 adds `ServerDataTypeUnknown`, it becomes `WriteRejectReason` 9.

### 5. Configuration endpoint

- `GET /api/devices/{deviceId}/configuration` on ManagementService, over HTTPS.
- It returns the device and the device's tags as one JSON document, following the rules of section 1.
- A device service calls it at start, after each `DeviceConfigurationChanged` or `TagConfigurationChanged`, and while Misconfigured (FDS-OPC-17.21).

The OPC UA settings of a device carry the key `reconnectOnFailedDiscovery`, a boolean that defaults to `true` when missing (FDS-CMP-03.18, 03.19, amendment 14).

### 6. Where the contract lives

This ADR is the source of truth. Each service keeps the names in one place of its own (ADR-0001, point 3). In the OPC UA device service that place is `Messaging/MessageContracts.cs`. Names and bodies that several services share live once in `src/Scada.Messaging/BrokerContracts.cs` and its message records (amendment 14). Each service tests its serialized bodies against the examples above.

## Decided with this ADR

These points were new in this ADR, not yet in any spec, and accepted by the owner on 2026-12-14:

1. **Routing key `device.{deviceId}`** on `scada.device-state`. Readers can bind to one device or to all (`device.*`).
2. **`DeviceStateMessage` body:** `deviceId`, `state`, `timestamp`, and (added 2026-12-14) `configurationOutdated`, with no error text. The reason for Misconfigured stays in the logs (URS-DAQ-10).
3. **Command bodies carry only `deviceId`.** The device service reloads the configuration over HTTPS.
4. **`WriteRejectReason` as an enum with the numbers above.** The order follows the SDS lines SDS-OPC-108 … 113, 116, 221, 189.
5. **Queue durability:** the command queue is durable, so a stop command is not lost while the service restarts. The write queue is non-durable, because a write after a restart would exceed the reply deadline anyway.
6. **No authentication scheme is decided here** for the HTTPS endpoint or for broker users. That needs a separate decision.
7. **Amendment 2026-12-16, owner decision:** device state Reconnecting is dropped. Every connection attempt, the first or one after a lost connection, is reported as Connecting (FDS-OPC 0.18.0). `DeviceState` value 3 stays reserved, and no other value is renumbered.
8. **Amendment 2026-12-16, owner decision:** arrays and structures are supported and published as JSON in `value`: an array as a JSON array, a structure as a JSON object (FDS-OPC, euromap77 FDS Q-04).
9. **Amendment 2026-12-17, owner decision:** the write queue is also exclusive, because RabbitMQ 4 refuses a non-durable queue that is not exclusive. The broker deletes the queue, with any waiting requests, when the device service's connection closes, and only one connection can read it.

10. **Amendment 2026-12-20, owner decision:** exchange `scada.device-discovery` and the `DiscoveryResultMessage` body above, for EUROMAP 77 discovery (euromap77 SDS Q-10, discovery part only). Facets are booleans, not an enum, so rule 1.3 does not apply. Every message carries the complete result for the device. Event, method call, and file transfer messages come in their own amendments with their phases.

11. **Amendment 2026-12-21, owner decision:** the `DiscoveryResultMessage` body is generic for every companion profile, replacing the body of amendment 10 before any reader existed (architecture review A1): `profile` as `InterfaceProfile`, `facets` as a list of facet profile URIs, `interfaces` with `identification`, `placeholders`, and `nestedPlaceholders` keyed by container BrowseName. Container keys are data, so they keep the server's spelling and are not camelCased.

12. **Amendment 2026-12-21, owner decision:** exchange `scada.device-events` and the `EventMessage` body above, the minimum for phase 2 (euromap77 SDS Q-10, event part). Routing key `device.{deviceId}` as on the other device exchanges. Event-type-specific fields and condition states are not in the body yet and come in a later amendment.

13. **Amendment 2026-12-21, owner decision:** queue `scada.device.{deviceId}.call` and the `MethodCallRequest` and `MethodCallResponse` bodies above, mirroring the write path, for phase 3 method calls (companion-interfaces SDS-CMP-70 to 86).

14. **Amendment 2026-12-22, owner decision:** the ManagementService queue on `scada.device-discovery` and `variables` in each Interface of `DiscoveryResultMessage` (additive under rule 1.2) (machine-description and companion-interfaces SDS). The `Discover` command and the settings key `automaticDiscovery` were dropped before release (owner decision 2026-12-22: discovery is always automatic). The settings key `reconnectOnFailedDiscovery` was added (owner decision 2026-12-22).

15. **Amendment 2026-12-22, owner decision:** the exchange `scada.device-events` and the `EventMessage` body are removed. Device services write events to the event store and alarm changes to the alarm database ([ADR-0004](0004-event-store-and-event-sourced-alarms.md)).

16. **Amendment 2026-12-24, proposed, awaiting owner decision:** The JobService ([ADR-0008](0008-production-ui-and-job-service.md)) also sends `MethodCallRequest` on `scada.device.{deviceId}.call`, to send production jobs to a device (jobs FDS and SDS). It receives `MethodCallResponse` on its own reply queue: non-durable, auto-delete, exclusive, named by the broker. The queue and the bodies are unchanged (additive under rule 1.2).

## Consequences

- **Positive:**
  - Every service, whatever its client library, implements the same documented contract.
  - The OPC UA SDS can drop `[PROPOSED]` from these names and close Q-14.
  - The device state message and configuration loading can be implemented.
- **Negative:**
  - Changing a name or an enum number now needs an ADR.
  - Each service keeps its own copy of the names and checks it against this ADR with tests.
  - There is no shared contracts package yet.
- **Neutral:** a shared contracts package (for example `Scada.Contracts`) can come later without changing the wire format.

## Follow-up

- Update the OPC UA SDS:
  - cite ADR-0002 in the messaging lines (SDS-OPC-96, 97, 106, 118, 131, 243, 244, 249);
  - remove `[PROPOSED]` from the names fixed here;
  - resolve Q-14.
- Specify the same contract in the TagService, AlarmService, HistorianService, and ManagementService specs when they are written.
