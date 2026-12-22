---
title: Machine description
level: SDS
area: MD
project: Scada.ManagementService
parents: [machine-description.fds.md]
status: Draft
owner: "@ivu"
version: 0.3.0
last_updated: 2026-12-22
---

# Machine description — Software Design

[machine-description.fds.md](machine-description.fds.md) is implemented by a sub-namespace `Scada.ManagementService.Messaging` for the broker, and by `Persistence` and `Endpoints` of `Scada.ManagementService` for storage and the interface. ManagementService has no broker code yet, so the broker lines follow the patterns of `Scada.OpcUaDeviceService.Messaging`. The wire contract is [ADR-0002](../../../../docs/adr/0002-message-wire-contract.md).

## Design

### Broker connection
- **SDS-MD-01** (FDS-MD-01.1) `Scada.ManagementService.csproj` shall reference the package `RabbitMQ.Client` 7.3.0, the version of `Scada.OpcUaDeviceService`.
- **SDS-MD-02** (FDS-MD-01.1) `RabbitMqOptions` shall bind the configuration section `RabbitMq` with the key `Uri`, default `amqp://localhost:5672/`, as SDS-OPC-247.
- **SDS-MD-03** (FDS-MD-01.1, 03.1) `BrokerConnection` shall create the connection factory with automatic recovery and a 10 s heartbeat, and retry a failed start-up attempt every 5000 ms, as SDS-OPC-349 and SDS-OPC-350.
- ~~**SDS-MD-04** (FDS-MD-01.1, 02.1) `BrokerContracts` in `src/Scada.Messaging/BrokerContracts.cs` shall hold the exchange `scada.device-discovery`, the queue `scada.management.device-discovery`, the queue prefix `scada.device.`, and the command type `Discover`.~~ Replaced by SDS-MD-36 (owner decision 2026-12-22: discovery is always automatic).

### Receiving a Discovery result message
- ~~**SDS-MD-05** (FDS-MD-01.1) `DiscoveryResultConsumer`, a `BackgroundService` added with `AddHostedService` in `Program.cs`, shall declare the durable topic exchange and the durable queue, bound with routing key `device.*`.~~ Replaced by SDS-MD-29 (owner decision 2026-12-22: non-durable queue).
- **SDS-MD-06** (FDS-MD-01.1) `DiscoveryResultConsumer` shall consume the queue with manual acknowledgement and handle each message in its own DI scope holding a `ManagementDbContext`.
- **SDS-MD-07** (FDS-MD-01.1, 01.3, 01.6) `DiscoveryResultReader` shall parse the body with `JsonDocument.Parse` and read `deviceId` as the key and `timestamp` as the Report time in UTC.
- **SDS-MD-08** (FDS-MD-01.6) If `DiscoveryResultReader` fails or finds no `deviceId` or `timestamp`, then `MachineDescriptionLog.Unreadable` shall log an Error with `{DeliveryTag}` and the exception.
- **SDS-MD-09** (FDS-MD-01.6) After an unreadable message, `DiscoveryResultConsumer` shall reject the message without requeue and write nothing to the database.
- **SDS-MD-10** (FDS-MD-01.5) `DiscoveryResultConsumer` shall look up the device with `db.Devices.AnyAsync`, so the query filter of SDS-CFG-13 makes an archived device count as having no Device configuration.
- **SDS-MD-11** (FDS-MD-01.5) If the device is not found, then `MachineDescriptionLog.UnknownDevice` shall log a Warning with `{DeviceId}`.
- **SDS-MD-12** (FDS-MD-01.5) After an unknown device, `DiscoveryResultConsumer` shall acknowledge the message and write nothing to the database.
- **SDS-MD-13** (FDS-MD-01.1, 01.2, 01.3) `DiscoveryResultConsumer` shall load the `MachineDescription` of the device, add a new one if none exists, set `ReportTime` and `Content` as the raw body text, and call `SaveChangesAsync` once.
- **SDS-MD-14** (FDS-MD-01.1) After the save, `DiscoveryResultConsumer` shall acknowledge the message.

### Stored Machine description
- **SDS-MD-15** (FDS-MD-01.1, 01.2, 01.3, 01.7) `MachineDescription` in `Persistence` shall be a class with `DeviceId` as its key, `ReportTime` as `DateTime`, and `Content` as `string`, so a device has at most one.
- **SDS-MD-16** (FDS-MD-01.7) `MachineDescriptionConfiguration` shall map it to the table `machine_descriptions` with `Content` as `jsonb` and `ReportTime` as `timestamp with time zone`, as SDS-CFG-09.
- **SDS-MD-17** (FDS-MD-01.7) `ManagementDbContext` shall expose `DbSet<MachineDescription> MachineDescriptions` and apply `MachineDescriptionConfiguration` in `OnModelCreating`.
- **SDS-MD-18** (FDS-MD-01.7) Migration `AddMachineDescriptions` in `Persistence/Migrations` shall create the table `machine_descriptions` with a restricted foreign key to `devices` and no navigation, as SDS-CFG-31.
- **SDS-MD-19** (FDS-MD-01.8) `DeviceEndpoints.DeleteAsync` shall remove the `MachineDescription` of the device in the same `SaveChangesAsync` that sets `ArchivedAt`, as SDS-CFG-12.
- **SDS-MD-20** (FDS-MD-01.9) `DiscoveryResultConsumer` and `DeviceEndpoints.DeleteAsync` shall be the only code that writes `MachineDescriptions`, and neither reads `IsEnabled` or `Settings` of the device.

### Reading
- **SDS-MD-21** (FDS-MD-01.4) `MachineDescriptionEndpoints` in `Endpoints` shall map `GET /api/devices/{deviceId:guid}/machine-description`, added in `Program.cs` as `MapMachineDescriptionEndpoints`.
- **SDS-MD-22** (FDS-MD-01.4) The GET handler shall read the row without tracking and return 200 with `MachineDescriptionDto`, holding `ReportTime` and `Content` as a `JsonElement` parsed from the stored text.
- **SDS-MD-23** (FDS-MD-01.4) If the device has no `MachineDescription`, then the GET handler shall return 404 `ProblemDetails` titled "Machine description not found" (see Q-01).
- **SDS-MD-24** (FDS-MD-01.4) If the device does not exist, then the GET handler shall return `ConfigurationResults.DeviceNotFound` as SDS-CFG-19.


### Requesting
- ~~**SDS-MD-25** (FDS-MD-02.1) `MachineDescriptionEndpoints` shall map `POST /api/devices/{deviceId:guid}/discovery` and return 202 Accepted without a body after `DeviceCommandPublisher.PublishDiscoverAsync` returns (see Q-02).~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-MD-26** (FDS-MD-02.1) If the device does not exist, then the POST handler shall return `ConfigurationResults.DeviceNotFound` and publish nothing.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-MD-27** (FDS-MD-02.1) `DeviceCommandPublisher`, a singleton, shall publish through the default exchange with routing key `scada.device.{deviceId}`, AMQP `type` `Discover`, content type `application/json`, and body `{ "deviceId": "…" }`.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**SDS-MD-28** (FDS-MD-02.1) `DeviceCommandPublisher` shall open its recovering connection and channel on the first publish, serialise publishes with a `SemaphoreSlim`, and dispose both when the host stops.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).

### Owner decisions 2026-12-22
- **SDS-MD-29** (FDS-MD-01.1) `DiscoveryResultConsumer`, a `BackgroundService` added with `AddHostedService`, shall declare the durable topic exchange and a non-durable, auto-delete, exclusive queue `scada.management.device-discovery` bound with `device.*`.
- **SDS-MD-30** (FDS-MD-01.1, 03.1) `BrokerConnection`, `RabbitMqOptions`, and the shared broker contracts shall live in the project `Scada.Messaging`, referenced by both services.
- **SDS-MD-31** (FDS-MD-01.10) The GET handler shall report a device without a Machine description with the 404 of SDS-MD-23.
- **SDS-MD-32** (FDS-MD-01.11) If the device lookup, load, or save of a received Machine description throws, then `DiscoveryResultConsumer` shall log an Error with the exception and reject the message without requeue.
- ~~**SDS-MD-33** (FDS-MD-02.2) If publishing the Discover command throws, then the POST handler shall let the global exception handler produce a 500 `ProblemDetails`, which keeps the status of a `BadHttpRequestException`.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- **SDS-MD-34** (FDS-MD-03.1) While the broker is unavailable, `DiscoveryResultConsumer` shall log the failure and retry through `BrokerConnection`, and never stop the host.
- ~~**SDS-MD-35** (FDS-MD-03.1, 02.2) If the broker is unavailable, then `DeviceCommandPublisher` shall log and throw, and open the connection again on the next publish.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- **SDS-MD-36** (FDS-MD-01.1) `BrokerContracts` in `src/Scada.Messaging/BrokerContracts.cs` shall hold the exchange `scada.device-discovery` and the queue `scada.management.device-discovery`.

## Open questions

- ~~**Q-01**~~ Resolved 2026-12-22 (owner): 404, SDS-MD-23 and SDS-MD-31, FDS-MD-01.10.
- ~~**Q-02**~~ Withdrawn 2026-12-22: the Discover command is removed.
- ~~**Q-03**~~ Resolved 2026-12-22 (owner): log an Error and reject without requeue, SDS-MD-32, FDS-MD-01.11.

## Changelog

- 0.1.0 2026-12-22 @ivu — Initial draft of SDS-MD-01 to 28 for FDS 0.1.0 (owner decisions 2026-12-22).
- 0.2.0 2026-12-22 @ivu — Owner decisions: Q-01 to Q-03 resolved, 05 replaced by 29 (non-durable queue), shared `Scada.Messaging` (30), new 31 to 34, 04 names `BrokerContracts`, 29 exclusive (RabbitMQ 4), 32 to 34 as built, `[PROPOSED]` dropped.
- 0.3.0 2026-12-22 @ivu — Owner decision: discovery is always automatic, 25 to 28, 33, 35 struck, 04 replaced by 36, 01 to 03 and 30 re-parented.
