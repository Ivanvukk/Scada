# ADR-0001: Use RabbitMQ.Client behind our own interfaces for device service messaging

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** @ivu
- **Applies to:** device services (first: `Scada.OpcUaDeviceService`). Other services: see *Scope*.

## Context

Device services publish tag value changes to RabbitMQ (`.doc/Infrastructure.md`). They also receive configuration changes, start and stop commands, and write requests from it. The OPC UA device service has demanding, very specific messaging rules (FDS `opc-ua-device.fds.md`, SDS `opc-ua-device.sds.md`):

- High throughput with low latency: 1,000 value changes per second, each published within 100 ms of the server notification (FDS-OPC-22.8, 22.4; FDS-OPC-22.3 with 10,000 was struck in FDS 0.9.0).
- Publisher confirms, batch publishing, and per-message failure isolation (SDS-OPC-98 … 105, 198).
- No buffering during a broker outage. Only current values are republished when the broker returns (FDS-OPC-15.8, owner decision 2026-12-10).
- Bad-quality values overtake queued values, and stale queued values are dropped (FDS-OPC-23.6, SDS-OPC-162, 182).
- Write requests use request–reply with a strict reply deadline and are never redelivered (FDS-OPC-16.12, 16.15 … 16.19).

The options were:

| Option | Fit |
|---|---|
| **`RabbitMQ.Client` 7.x** (official client, MIT) | Full control over channels, batching, confirms, and acknowledgements. Async-only API. We write the request–reply and consumer handling ourselves. |
| **Wolverine** (MIT) | Strong handler model, request–reply, retries, and an outbox. But it adds its own envelope, buffering, and retry behaviour, which conflicts with the no-buffering, drop-stale, and Bad-first rules. We would have to disable it or work around it. |
| **MassTransit** | Similar trade-offs to Wolverine. Recent major versions are commercially licensed. |

## Decision

1. Device services use **`RabbitMQ.Client` 7.x** directly. Pin the exact version in the csproj.
2. All broker access sits behind **interfaces owned by the service**, for example `ITagValuePublisher`. Only the implementing classes, for example `RabbitMqTagValuePublisher`, reference `RabbitMQ.*` types. No RabbitMQ type appears in an interface, a domain type, or a message contract.
3. The **wire contract is library-neutral**, so that any service can produce or consume our messages with any client library:
   - Bodies are UTF-8 JSON, with content type `application/json`.
   - Correlation and replies use only the standard AMQP properties: `message-id`, `correlation-id`, `reply-to`, `timestamp`, `type`.
   - No library-specific envelope or headers are required to read a message.
   - Exchange, queue, and routing-key names and serializer settings are defined in one place per service.

## Scope

This ADR decides the library for **device services**. TagService, HistorianService, AlarmService, and ManagementService may choose differently, for example Wolverine for its handler model, as long as they honour the library-neutral wire contract in point 3.

## Consequences

- **Positive:** the hot path and the outage, stale-value, and Bad-first rules are implemented exactly as specified, with no framework behaviour to switch off. Tests use fakes behind our interfaces. Replacing the library later changes only the implementing classes.
- **Negative:** we write and maintain the connection recovery, the initial-connect retry (SDS-OPC-103), consumers, and request–reply ourselves. There is no built-in outbox, which is intended under FDS-OPC-15.8.
- **Neutral:** the dependency is the official RabbitMQ client, maintained by the RabbitMQ team.

## Follow-up

- **ADR-0002 (to write): message wire contract.** It fixes the concrete names and bodies shared with other services: exchanges `scada.tag-values` and `scada.device-state`, queues `scada.device.{id}` and `scada.device.{id}.write`, routing key `tag.{TagId}`, JSON field names, `WriteResult`, rejection reasons, and the numeric values of every enum on the wire (owner decision 2026-12-10: enums are sent as integers and mapped to text by the consumer). These are now proposed in the OPC UA SDS, open question Q-14.
- Update the SDS so that SDS-OPC-96 … 105 cite this ADR, and remove the `[PROPOSED]` mark from `RabbitMQ.Client`.
