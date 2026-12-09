---
title: OPC UA device service
level: FDS
area: OPC
project: Scada.OpcUaDeviceService
parents: []                              # no URS exists yet, see Q-01
status: Draft
owner: "@ivu"
version: 0.2.0
last_updated: 2026-12-09
---

# OPC UA device service — Functional Design

The service connects the Scada system to one OPC UA server, acquires and filters the values of the device's tags, publishes them to the consumers, and writes values to output tags, as one implementation of the DeviceService in [Services.md](../../../../.doc/Services.md).

> **Traceability note:** no URS exists yet. Every group below is marked `· from URS pending (Q-01)` instead of a URS ID. This FDS cannot move to `In Review` until Q-01 is resolved.

## Terms

- **Service:** one running instance of OpcUaDeviceService.
- **Device:** the configured OPC UA data source served by the service.
- **Server:** the OPC UA server (PLC, gateway, or soft-PLC) that the device points to.
- **ManagementService:** the service that owns all configuration and starts and stops device containers, see [Services.md](../../../../.doc/Services.md).
- **Consumers:** TagService, HistorianService, and AlarmService.
- **Message broker:** the system RabbitMQ broker, see [Infrastructure.md](../../../../.doc/Infrastructure.md).
- **Settings:** the device's endpoint URL, security mode, publishing interval, session timeout, and auto-accept option.
- **Security mode:** one of None, Sign, or SignAndEncrypt.
- **Authentication mode:** one of None (anonymous), UserName, or Certificate.
- **Reconnect period:** the configured delay between connection attempts of a device.
- **Active tag:** an enabled tag of type Input or Output assigned to the device.
- **Tag address:** the OPC UA NodeId of a tag, for example `ns=3;s=Tank01.Level`.
- **Scan rate:** the per-tag sampling interval in ms requested from the server.
- **Credential:** a user name and password, or a PKCS#12 (.pfx) file holding a user certificate with private key and its password.
- **Secret store** [PROPOSED]**:** the source from which the service reads credentials by the device's credential reference.
- **Application certificate:** the X.509 certificate that identifies the service to the server on the secure channel.
- **User certificate:** the X.509 certificate that identifies the user for Certificate authentication.
- **Trust lists:** the trusted and the rejected server certificate lists kept by the service.
- **Auto-accept:** the device option that makes the service accept untrusted server certificates.
- **Host name:** the host name of the machine running the service.
- **Quality:** the reliability of a value: Good, Uncertain, or Bad.
- **Deadband:** the per-tag absolute minimum change of a numeric value, relative to the last published value of that tag.
- **Value-changed message:** the message announcing a new tag value to the consumers.
- **Write request** [PROPOSED]**:** a request-response message from TagService asking to write a value to an Output tag.
- **Configuration change message** [PROPOSED]**:** a "Device config changed" or "Tag config changed" message from ManagementService.
- **Start command, stop command** [PROPOSED]**:** messages from ManagementService that start or stop the device.
- **Device state:** one of Stopped (not running), Connecting (establishing a connection), Connected (receiving data), Reconnecting (connection lost, reconnecting), or Faulted (failed, will retry).
- **Reconnection stopped:** after a connection loss, automatic reconnection has given up and no further attempt is scheduled.
- **Device state message** [PROPOSED]**:** a message announcing the current device state to ManagementService and the UI.
- **Health check endpoint** [PROPOSED]**:** an endpoint that container orchestration polls to check the service.

## Requirements

### FDS-OPC-01 Configuration loading · from URS pending (Q-01)

- **FDS-OPC-01.1** When the service starts, the service shall load the device configuration and the configuration of the device's tags.
- **FDS-OPC-01.2** The service shall obtain the device and tag configuration from ManagementService over HTTPS. (see Q-03)
- **FDS-OPC-01.3** If the configured device type is not OPC UA, then the service shall not connect to any server. (see Q-04)
- **FDS-OPC-01.4** While the device is disabled, the service shall not connect to the server.
- **FDS-OPC-01.5** The service shall monitor only active tags.

### FDS-OPC-02 Settings validation · from URS pending (Q-01)

- **FDS-OPC-02.1** If the endpoint URL is not an absolute URL with scheme `opc.tcp`, `https`, `opc.https`, or `opc.wss`, then the service shall treat the settings as invalid.
- **FDS-OPC-02.2** If the security mode is not None, Sign, or SignAndEncrypt, then the service shall treat the settings as invalid.
- **FDS-OPC-02.3** If the publishing interval is ≤ 0 ms, then the service shall treat the settings as invalid.
- **FDS-OPC-02.4** If the session timeout is ≤ 0 ms, then the service shall treat the settings as invalid.
- **FDS-OPC-02.5** When the settings are invalid, the service shall report every validation error found, not only the first. (see Q-05)

### FDS-OPC-03 Configuration defaults · from URS pending (Q-01)

- **FDS-OPC-03.1** Where no reconnect period is configured, the service shall use a reconnect period of 5000 ms.
- **FDS-OPC-03.2** Where no security mode is configured, the service shall use security mode SignAndEncrypt.
- **FDS-OPC-03.3** Where no publishing interval is configured, the service shall use a publishing interval of 1000 ms.
- **FDS-OPC-03.4** Where no session timeout is configured, the service shall use a session timeout of 60000 ms.
- **FDS-OPC-03.5** Where auto-accept is not configured, the service shall treat auto-accept as off.
- **FDS-OPC-03.6** The production configuration shipped with the service shall set security mode SignAndEncrypt. (see Q-10)
- **FDS-OPC-03.7** The production configuration shipped with the service shall set auto-accept off. (see Q-10)

### FDS-OPC-04 Credentials · from URS pending (Q-01)

- **FDS-OPC-04.1** Where the authentication mode is UserName or Certificate, the service shall read the credential from the secret store by the device's credential reference.
- **FDS-OPC-04.2** The service shall not read credentials from the device settings.
- **FDS-OPC-04.3** The service shall not write any password, private key, or certificate password to its logs.
- **FDS-OPC-04.4** The service shall keep credentials encrypted at rest. (see Q-09)
- **FDS-OPC-04.5** If the authentication mode requires a credential that is missing or incomplete, then the service shall report an error naming the device and the missing credential item. (see Q-08)

### FDS-OPC-05 Runtime configuration and control · from URS pending (Q-01)

- **FDS-OPC-05.1** When a device configuration change message is received, the service shall apply the new device configuration without restarting its process. (see Q-06)
- **FDS-OPC-05.2** When a tag configuration change message is received, the service shall apply the new tag configuration without restarting its process. (see Q-06)
- **FDS-OPC-05.3** When a start command is received from ManagementService, the service shall start connecting the device.
- **FDS-OPC-05.4** When a stop command is received from ManagementService, the service shall close the session.

### FDS-OPC-06 Connection and session · from URS pending (Q-01)

- **FDS-OPC-06.1** The service shall connect to the configured endpoint URL with the configured security mode. (see Q-11)
- **FDS-OPC-06.2** The service shall request the configured session timeout from the server.
- **FDS-OPC-06.3** The service shall name the session `Scada.` followed by the device name.
- **FDS-OPC-06.4** If the connection to the server is lost, then the service shall retry connecting with the reconnect period between attempts.
- **FDS-OPC-06.5** If the initial connection attempt fails, then the service shall retry connecting after the reconnect period.
- **FDS-OPC-06.6** If reconnection stopped, then the service shall start a new connection attempt within 1 reconnect period. (see Q-07)
- **FDS-OPC-06.7** When the service shuts down, the service shall close the session on the server.

### FDS-OPC-07 Application certificate · from URS pending (Q-01)

- **FDS-OPC-07.1** When the service starts and no application certificate exists, the service shall create a self-signed application certificate.
- **FDS-OPC-07.2** The service shall create the application certificate with a 2048-bit RSA key.
- **FDS-OPC-07.3** The service shall create the application certificate with common name `Scada.OpcUaDeviceService` and a domain component equal to the host name.
- **FDS-OPC-07.4** The service shall identify itself with application URI `urn:`, followed by the host name, followed by `:Scada.OpcUaDeviceService`.
- **FDS-OPC-07.5** When the service container is restarted, the service shall present the same application certificate as before the restart.

### FDS-OPC-08 Server trust · from URS pending (Q-01)

- **FDS-OPC-08.1** If the server certificate is not in the trusted list, then the service shall refuse the connection.
- **FDS-OPC-08.2** Where auto-accept is on, the service shall accept a server certificate that is not in the trusted list.
- **FDS-OPC-08.3** When the service refuses a server certificate, the service shall add that certificate to the rejected list.
- **FDS-OPC-08.4** When a server certificate is in the trusted list, the service shall accept it.
- **FDS-OPC-08.5** If the endpoint host name does not match a host name in the server certificate, then the service shall refuse the connection.
- **FDS-OPC-08.6** When the service container is restarted, the service shall keep the trust lists unchanged.

### FDS-OPC-09 Authentication · from URS pending (Q-01)

- **FDS-OPC-09.1** Where the authentication mode is None, the service shall open an anonymous session.
- **FDS-OPC-09.2** Where the authentication mode is UserName, the service shall authenticate with the user name and password of the credential. (see Q-12)
- **FDS-OPC-09.3** Where the authentication mode is Certificate, the service shall authenticate with the user certificate from the credential's PKCS#12 file.

### FDS-OPC-10 Data acquisition · from URS pending (Q-01)

- **FDS-OPC-10.1** While the device is Connected, the service shall monitor all active tags through one subscription.
- **FDS-OPC-10.2** The service shall create the subscription with the configured publishing interval.
- **FDS-OPC-10.3** The service shall monitor each active tag at its tag address with a sampling interval equal to its scan rate.
- **FDS-OPC-10.4** When the device has connected or reconnected, the service shall publish the first value received for every active tag, regardless of deadband.
- **FDS-OPC-10.5** Where a monitored item queue size is configured, the service shall request that queue size from the server. (see Q-13)
- **FDS-OPC-10.6** Where a queue overflow policy of discard-oldest or discard-newest is configured, the service shall request that policy from the server. (see Q-13)

### FDS-OPC-11 Tag errors · from URS pending (Q-01)

- **FDS-OPC-11.1** If a tag address is not a valid NodeId, then the service shall publish that tag with Bad quality.
- **FDS-OPC-11.2** If a tag address is not a valid NodeId, then the service shall log an error identifying the tag.
- **FDS-OPC-11.3** If a tag address is not a valid NodeId, then the service shall keep acquiring all other active tags.
- **FDS-OPC-11.4** If the server rejects the monitoring of a tag, then the service shall publish that tag with Bad quality.
- **FDS-OPC-11.5** If the server rejects the monitoring of a tag, then the service shall log the tag and the server status code.

### FDS-OPC-12 Quality and timestamps · from URS pending (Q-01)

- **FDS-OPC-12.1** When the server reports a Good status code for a value, the service shall assign quality Good.
- **FDS-OPC-12.2** When the server reports an Uncertain status code for a value, the service shall assign quality Uncertain.
- **FDS-OPC-12.3** When the server reports a status code that is neither Good nor Uncertain, the service shall assign quality Bad.
- **FDS-OPC-12.4** The service shall use the server source timestamp as the value timestamp.
- **FDS-OPC-12.5** If a value has no source timestamp, then the service shall use the server publish time as the value timestamp.
- **FDS-OPC-12.6** If the connection to the server is lost, then the service shall publish every active tag with Bad quality within 1 publishing interval. (see Q-14)

### FDS-OPC-13 Change filtering · from URS pending (Q-01)

- **FDS-OPC-13.1** When a numeric value differs from the last published value of its tag by less than the deadband, the service shall not publish it.
- **FDS-OPC-13.2** When a numeric value differs from the last published value of its tag by at least the deadband, the service shall publish it. (see Q-15)
- **FDS-OPC-13.3** When a value and its quality equal the last published value and quality of its tag, the service shall not publish it.
- **FDS-OPC-13.4** When the quality of a tag changes, the service shall publish the value regardless of deadband.

### FDS-OPC-14 Value conversion and scaling · from URS pending (Q-01)

- **FDS-OPC-14.1** The service shall convert each value to the data type configured for its tag before publishing. (see Q-16)
- **FDS-OPC-14.2** If a value cannot be converted to the tag's data type, then the service shall publish that tag with Bad quality.
- **FDS-OPC-14.3** Where raw and scaled ranges are configured for a tag, the service shall scale the value linearly from the raw range to the scaled range. (see Q-02)

### FDS-OPC-15 Publishing · from URS pending (Q-01)

- **FDS-OPC-15.1** When a tag value passes change filtering, the service shall publish a value-changed message to the message broker.
- **FDS-OPC-15.2** The value-changed message shall contain the tag identifier, value, quality, and value timestamp.
- **FDS-OPC-15.3** The value-changed message shall state the value timestamp in UTC.
- **FDS-OPC-15.4** While the message broker is slow to accept messages, the service shall keep accepting server notifications with no gap longer than 1 publishing interval. (see Q-17)
- **FDS-OPC-15.5** While the message broker is unavailable, the service shall buffer value-changed messages up to a bounded maximum. (see Q-18)
- **FDS-OPC-15.6** When the message broker becomes available again, the service shall publish the buffered value-changed messages. (see Q-18)
- **FDS-OPC-15.7** If the buffer is full, then the service shall discard value-changed messages by the configured overflow policy. (see Q-18)

### FDS-OPC-16 Writing · from URS pending (Q-01)

- **FDS-OPC-16.1** When a write request for an Output tag is received from TagService, the service shall write the value to the tag address on the server.
- **FDS-OPC-16.2** If a write request targets a tag with read-only data access, then the service shall reject it without writing to the server.
- **FDS-OPC-16.3** When the service writes a value, the service shall convert it to the server data type of the tag address.
- **FDS-OPC-16.4** When a write completes, the service shall return the result status to the requester. (see Q-19)

### FDS-OPC-17 Device state · from URS pending (Q-01)

- **FDS-OPC-17.1** When the service starts, the service shall enter device state Stopped.
- **FDS-OPC-17.2** When a connection attempt starts, the service shall enter device state Connecting.
- **FDS-OPC-17.3** When the session and the subscription have been created, the service shall enter device state Connected.
- **FDS-OPC-17.4** When the connection is lost and reconnection is in progress, the service shall enter device state Reconnecting.
- **FDS-OPC-17.5** If a connection attempt fails, then the service shall enter device state Faulted.
- **FDS-OPC-17.6** If reconnection stopped, then the service shall enter device state Faulted.
- **FDS-OPC-17.7** When the session has been closed, the service shall enter device state Stopped.

### FDS-OPC-18 Device state reporting · from URS pending (Q-01)

- **FDS-OPC-18.1** When the device state changes, the service shall log the previous and the new device state.
- **FDS-OPC-18.2** When the device state changes, the service shall publish a device state message within 1 s. (see Q-20)

### FDS-OPC-19 Error handling · from URS pending (Q-01)

- **FDS-OPC-19.1** If loading the configuration fails, then the service shall retry loading it after the reconnect period.
- **FDS-OPC-19.2** If the settings are invalid, then the service shall retry loading the configuration after the reconnect period.
- **FDS-OPC-19.3** If loading or validating the configuration fails, then the service process shall keep running.
- **FDS-OPC-19.4** If closing the session fails, then the service shall log the error.
- **FDS-OPC-19.5** If closing the session fails during shutdown, then the service shall complete its shutdown normally. (see Q-21)
- **FDS-OPC-19.6** If processing or publishing one value fails, then the service shall continue processing and publishing the other values of the same and later notifications.

### FDS-OPC-20 Logging and health · from URS pending (Q-01)

- **FDS-OPC-20.1** The service shall write a structured log entry for every connection event.
- **FDS-OPC-20.2** The service shall write a structured log entry for every error.
- **FDS-OPC-20.3** The service shall log messages of the OPC UA communication stack only at severity Warning or higher.
- **FDS-OPC-20.4** The service shall expose a health check endpoint for container orchestration. (see Q-22)

### FDS-OPC-21 Metrics and traces · from URS pending (Q-01)

- **FDS-OPC-21.1** The service shall export the device state as an OpenTelemetry metric.
- **FDS-OPC-21.2** The service shall export the number of published values per second as an OpenTelemetry metric.
- **FDS-OPC-21.3** The service shall export the publish latency as an OpenTelemetry metric.
- **FDS-OPC-21.4** The service shall export the error count as an OpenTelemetry metric.
- **FDS-OPC-21.5** The service shall export OpenTelemetry traces. (see Q-23)

### FDS-OPC-22 Deployment and performance · from URS pending (Q-01)

- **FDS-OPC-22.1** Each service instance shall serve exactly one device.
- **FDS-OPC-22.2** The service shall run as a container image.
- **FDS-OPC-22.3** The service shall acquire and publish at least 10,000 active tags per device at a publishing interval of 1000 ms. (see Q-24)
- **FDS-OPC-22.4** The service shall publish a value-changed message within 100 ms (p95) after receiving the server notification.

## Out of scope

- Storing configuration — owned by ManagementService.
- Live tag values, history, and alarms — owned by TagService, HistorianService, and AlarmService.
- OPC UA server functionality — the service is a client only.
- Events and alarms from the server — not acquired by this service.
- Browsing the server address space — tags are configured by address.
- Development environment and test plan — not functional behavior.

## Open questions

- **Q-01** [BLOCKING] @ivu — No URS exists, so no group has a traceable parent. Which URS items cover this service? Default: write `docs/requirements/data-acquisition.urs.md` with the user needs behind groups 01–22 and replace every "URS pending" with the URS ID.
- **Q-02** [BLOCKING] @ivu — Does linear scaling belong in this service or in TagService? Default: TagService scales, and FDS-OPC-14.3 is removed here.
- **Q-03** @ivu — Is local configuration still allowed once ManagementService over HTTPS is available? Default: ManagementService is the only source in production, local configuration is allowed in development only.
- **Q-04** @ivu — On a non-OPC UA device type, should the service exit or stay idle? Default: log an error, enter device state Faulted, and stay idle until stopped.
- **Q-05** @ivu — Where are validation errors reported? Default: one Error-level log entry per validation error, and device state Faulted.
- **Q-06** @ivu — Within what time must a configuration change take effect, and may a device change reconnect the session? Default: within 1 reconnect period; tag-only changes do not reconnect the session.
- **Q-07** @ivu — How quickly must "reconnection stopped" be detected? Default: a new connection attempt starts within 1 reconnect period after reconnection stopped (FDS-OPC-06.6).
- **Q-08** @ivu — What must a missing-credential error contain, and which state follows? Default: device name and missing credential item (never the secret), device state Faulted, retry after the reconnect period.
- **Q-09** @ivu — Is encryption at rest a duty of the service or of the secret store? Default: of the secret store; the service never persists credentials itself.
- **Q-10** [BLOCKING] @ivu — Auto-accept and security mode None are "development only". Must the service enforce this outside development? Default: not enforced, but the service logs a warning at every connect while either is active.
- **Q-11** @ivu — Which security policy is used for the configured security mode? Default: the most secure policy the server offers for that mode.
- **Q-12** [BLOCKING] @ivu — UserName authentication "should be used only with Sign or SignAndEncrypt". Must the service refuse UserName with security mode None? Default: treat the settings as invalid.
- **Q-13** @ivu — Are queue size and overflow policy per tag or per device, and what applies when unset? Default: per tag, server default when unset.
- **Q-14** [BLOCKING] @ivu — Safety relevant: within what time after connection loss must Bad quality be published, and with which timestamp? Default: within 1 publishing interval (FDS-OPC-12.6), timestamped with the detection time.
- **Q-15** @ivu — How is filtering done when the deadband is 0 or unset, and for non-numeric values? Default: every value change is published.
- **Q-16** @ivu — How are arrays, structures, localized text, and date-time values converted? Default: arrays and structures give Bad quality, localized text becomes its text, date-time becomes a UTC timestamp.
- **Q-17** @ivu — What broker slowness must FDS-OPC-15.4 tolerate? Default: broker acknowledgements delayed by up to 10 s.
- **Q-18** [BLOCKING] @ivu — Buffer limit, overflow policy, and order while the broker is unavailable? Default: 100,000 messages, discard oldest, publish in original order.
- **Q-19** @ivu — Writes: timeout, and treatment of writes to Input tags? Default: 5000 ms timeout returning a timeout status, and writes to Input tags are rejected.
- **Q-20** @ivu — Over which channel and within which time is the device state published? Default: a device state message on the message broker within 1 s (FDS-OPC-18.2).
- **Q-21** @ivu — What does "shall not stop the process" mean for a session-close failure during shutdown? Default: shutdown completes with exit code 0.
- **Q-22** @ivu — What makes the service healthy? Default: liveness while the process responds, readiness while the device state is Connected.
- **Q-23** @ivu — Which operations must produce traces? Default: one span per published batch and one per write request.
- **Q-24** @ivu — What is the pass criterion for 10,000 tags? Default: FDS-OPC-22.4 holds and no value change is lost with deadband 0.
- **Q-25** @ivu — The area code `OPC` is not registered because `docs/requirements/README.md` does not exist. Default: register `OPC` for the OPC UA device service.

## Changelog

- 0.1.0 2026-12-07 @ivu — Initial free-form draft (old IDs OPC-CFG-01 … OPC-NFR-04, with implementation status marks).
- 0.2.0 2026-12-09 @ivu — Converted to kit format: one-line EARS requirements under groups FDS-OPC-01 … 22, design and implementation-status content removed for a future SDS, ambiguities moved to Open questions.
