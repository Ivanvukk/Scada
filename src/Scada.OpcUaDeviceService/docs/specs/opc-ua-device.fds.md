---
title: OPC UA device service
level: FDS
area: OPC
project: Scada.OpcUaDeviceService
parents: [URS-SYS-05, URS-SYS-06, URS-SYS-08, URS-SYS-09, URS-SYS-10, URS-SYS-12, URS-SYS-14, URS-SYS-16, URS-SYS-18, URS-SYS-23, URS-DAQ-01, URS-DAQ-02, URS-DAQ-03, URS-DAQ-04, URS-DAQ-05, URS-DAQ-06, URS-DAQ-07, URS-DAQ-08, URS-SEC-01, URS-SEC-02, URS-SEC-03, URS-SEC-04, URS-SEC-05, URS-SEC-06, URS-SEC-07]
status: Draft
owner: "@ivu"
version: 0.7.0
last_updated: 2026-12-10
---

# OPC UA device service — Functional Design

The service connects the Scada system to one OPC UA server, acquires and filters the values of the device's tags, publishes them to the consumers, and writes values to output tags, as one implementation of the DeviceService in [Services.md](../../../../.doc/Services.md).

## Terms

- **Service:** one running instance of OpcUaDeviceService.
- **Device:** the configured OPC UA data source served by the service.
- **Server:** the OPC UA server (PLC, gateway, or soft-PLC) that the device points to.
- **ManagementService:** the service that owns all configuration and starts and stops device containers, see [Services.md](../../../../.doc/Services.md).
- **Consumers:** TagService, HistorianService, and AlarmService.
- **Message broker:** the system RabbitMQ broker, see [Infrastructure.md](../../../../.doc/Infrastructure.md).
- **Settings:** the device's endpoint URL, security mode, publishing interval, session timeout, reconnect period, authentication mode, and auto-accept option.
- **Security mode:** one of None, Sign, or SignAndEncrypt.
- **Authentication mode:** one of None (anonymous), UserName, or Certificate.
- **Reconnect period:** the configured delay between connection attempts of a device.
- **Active tag:** an enabled tag of type Input or Output assigned to the device.
- **Tag address:** the OPC UA NodeId of a tag, for example `ns=3;s=Tank01.Level`.
- **Server data type:** the data type that the server reports for the node at a tag address.
- **Scan rate:** the per-tag sampling interval in ms requested from the server.
- **Queue size** [PROPOSED]**:** the number of values the server keeps for one monitored tag between two publishes.
- **Queue overflow policy** [PROPOSED]**:** whether the server discards the oldest or the newest queued value when the queue of a monitored tag is full.
- **Credential:** a user name and password, or a PKCS#12 (.pfx) file holding a user certificate with private key and its password.
- **Credential reference:** the identifier in the device configuration by which the service finds the device's credential in the secret store.
- **Incomplete credential:** a credential that lacks an item its authentication mode requires (see Q-08).
- **Secret store** [PROPOSED]**:** the source from which the service reads credentials by the device's credential reference.
- **Application certificate:** the X.509 certificate that identifies the service to the server on the secure channel.
- **User certificate:** the X.509 certificate that identifies the user for Certificate authentication.
- **Trust lists:** the trusted and the rejected server certificate lists kept by the service.
- **Auto-accept:** the device option that makes the service accept untrusted server certificates.
- **Host name:** the host name of the machine running the service.
- **Quality:** the reliability of a value: Good, Uncertain, or Bad.
- **Numeric value:** a value whose configured tag data type is an integer or floating-point number.
- **Non-finite value:** a floating-point value that is NaN, positive infinity, or negative infinity.
- **Last published value:** the last value and quality published for a tag since the device last entered Connected.
- **Deadband:** the per-tag absolute minimum change of a numeric value, relative to the last published value of that tag.
- **Value-changed message:** the message announcing a new tag value to the consumers.
- **Value queue:** the bounded store of values that passed change filtering and wait to be accepted by the message broker.
- **Overflow episode:** the period from the first value discarded because the value queue is full until the first new value enters the value queue without a discard (see Q-46).
- **Raw and scaled ranges:** the configured RawMin to RawMax and ScaledMin to ScaledMax of a tag, used for linear scaling.
- **Publish latency:** the time from receiving a server notification to the message broker accepting the resulting value-changed message.
- **Keep-alive message:** the message the server sends on the subscription when it has no notification to send.
- **Keep-alive interval:** the longest time the server waits without a notification before it sends a keep-alive message.
- **Last server contact:** the time at which the service last received a notification or keep-alive message from the server.
- **Write request** [PROPOSED]**:** a request-response message from TagService asking to write a value to an Output tag.
- **Request timestamp** [PROPOSED]**:** the UTC time, stated in a write request, at which the requester created it.
- **Request age:** the time from the request timestamp to the service receiving the write request (see Q-35).
- **Reply deadline:** 5000 ms after the service receives a write request.
- **Outcome unknown** [PROPOSED]**:** a write status, distinct from every rejection, telling the requester that the value may or may not have been written to the server.
- **Configuration change message** [PROPOSED]**:** a "Device config changed" or "Tag config changed" message from ManagementService.
- **Start command, stop command** [PROPOSED]**:** messages from ManagementService that start or stop the device.
- **Device state:** one of Stopped (not running), Connecting (establishing a connection), Connected (receiving data), Reconnecting (connection lost, reconnecting), Faulted (failed, will retry), or Misconfigured (configuration invalid, no connection until a valid configuration is received).
- **Reconnection stopped:** after a connection loss, automatic reconnection has given up and no further attempt is scheduled.
- **Connection event:** the start or the outcome of one connection or reconnection attempt, whether or not the device state changes.
- **Device state message** [PROPOSED]**:** a message announcing the current device state to ManagementService and the UI.
- **Health check endpoint** [PROPOSED]**:** an endpoint that container orchestration polls to check the service.
- **Error count:** the number of log entries at severity Error that the service has written since its process started.
- **Reference host** [PROPOSED]**:** the machine on which performance requirements are tested, see Q-24.

## Requirements

### FDS-OPC-01 Configuration loading · from URS-DAQ-01, URS-DAQ-02, URS-DAQ-03, URS-DAQ-04

- **FDS-OPC-01.1** When the service starts, the service shall load the device configuration and the configuration of the device's tags.
- **FDS-OPC-01.2** The service shall obtain the device and tag configuration from ManagementService over HTTPS. (see Q-03)
- **FDS-OPC-01.3** If the configured device type is not OPC UA, then the service shall not connect to any server. (see Q-04)
- **FDS-OPC-01.4** While the device is disabled, the service shall not connect to the server.
- **FDS-OPC-01.5** The service shall monitor only active tags.

### FDS-OPC-02 Settings validation · from URS-DAQ-05, URS-SYS-05

- **FDS-OPC-02.1** If the endpoint URL is not an absolute URL with scheme `opc.tcp`, `https`, `opc.https`, or `opc.wss`, then the service shall treat the settings as invalid.
- **FDS-OPC-02.2** If the security mode is not None, Sign, or SignAndEncrypt, then the service shall treat the settings as invalid.
- **FDS-OPC-02.3** If the publishing interval is ≤ 0 ms, then the service shall treat the settings as invalid.
- **FDS-OPC-02.4** If the session timeout is ≤ 0 ms, then the service shall treat the settings as invalid.
- **FDS-OPC-02.5** If the settings are invalid, then the service shall report every validation error found, not only the first. (see Q-05)
- **FDS-OPC-02.6** If the device configuration cannot be parsed, then the service shall treat the settings as invalid.
- **FDS-OPC-02.7** If the reconnect period is ≤ 0 ms, then the service shall treat the settings as invalid.
- **FDS-OPC-02.8** If the authentication mode is not None, UserName, or Certificate, then the service shall treat the settings as invalid.
- **FDS-OPC-02.9** If the scan rate of a tag is ≤ 0 ms, then the service shall publish that tag with Bad quality. (see Q-27)
- **FDS-OPC-02.10** If the deadband of a tag is < 0, then the service shall publish that tag with Bad quality. (see Q-27)

### FDS-OPC-03 Configuration defaults · from URS-SYS-09

- **FDS-OPC-03.1** Where no reconnect period is configured, the service shall use a reconnect period of 5000 ms.
- **FDS-OPC-03.2** Where no security mode is configured, the service shall use security mode SignAndEncrypt.
- **FDS-OPC-03.3** Where no publishing interval is configured, the service shall use a publishing interval of 500 ms.
- **FDS-OPC-03.4** Where no session timeout is configured, the service shall use a session timeout of 60000 ms.
- **FDS-OPC-03.5** Where auto-accept is not configured, the service shall treat auto-accept as off.
- ~~**FDS-OPC-03.6** The production configuration shipped with the service shall set security mode SignAndEncrypt. (see Q-10)~~ Removed in 0.6.0 — owner decision 2026-12-10: the production configuration shipped with the service is the defaults, so this duplicates FDS-OPC-03.2.
- ~~**FDS-OPC-03.7** The production configuration shipped with the service shall set auto-accept off. (see Q-10)~~ Removed in 0.6.0 — owner decision 2026-12-10: the production configuration shipped with the service is the defaults, so this duplicates FDS-OPC-03.5.

### FDS-OPC-04 Credentials · from URS-SEC-01, URS-SEC-02, URS-DAQ-05

- **FDS-OPC-04.1** Where the authentication mode is UserName or Certificate, the service shall read the credential from the secret store by the device's credential reference.
- **FDS-OPC-04.2** The service shall not read credentials from the device settings.
- **FDS-OPC-04.3** The service shall not write any password, private key, or certificate password to its logs.
- **FDS-OPC-04.4** The service shall not write credentials to persistent storage. (see Q-09)
- **FDS-OPC-04.5** If the authentication mode requires a credential that is missing or incomplete, then the service shall report an error naming the device and the missing credential item. (see Q-08)

### FDS-OPC-05 Runtime configuration and control · from URS-SYS-12

- **FDS-OPC-05.1** When a device configuration change message is received, the service shall apply the new device configuration within 1 reconnect period without restarting its process. (see Q-06)
- **FDS-OPC-05.2** When a tag configuration change message is received, the service shall apply the new tag configuration within 1 reconnect period without reconnecting the session. (see Q-06)
- ~~**FDS-OPC-05.3** When a start command is received from ManagementService, the service shall start connecting the device.~~ Removed in 0.6.0 — owner decision 2026-12-10: a start command never overrides a disabled device (Q-26 resolved), replaced by FDS-OPC-05.8.
- **FDS-OPC-05.4** When a stop command is received from ManagementService, the service shall close the session.
- **FDS-OPC-05.5** While the device is stopped by a stop command, the service shall not connect to the server. (see Q-44)
- **FDS-OPC-05.6** While the device is disabled, when a start command is received, the service shall not connect to the server.
- **FDS-OPC-05.7** While the device is disabled, when a start command is received, the service shall log a warning naming the device.
- **FDS-OPC-05.8** While the device is enabled and not in device state Misconfigured, when a start command is received from ManagementService, the service shall start connecting the device.

### FDS-OPC-06 Connection and session · from URS-SYS-10, URS-SYS-12

- **FDS-OPC-06.1** The service shall connect to the configured endpoint URL with the configured security mode. (see Q-11)
- **FDS-OPC-06.2** The service shall request the configured session timeout from the server.
- **FDS-OPC-06.3** The service shall name the session `Scada.` followed by the device name.
- **FDS-OPC-06.4** If the connection to the server is lost, then the service shall retry connecting with the reconnect period between attempts.
- **FDS-OPC-06.5** If the initial connection attempt fails, then the service shall retry connecting after the reconnect period.
- **FDS-OPC-06.6** If reconnection stopped, then the service shall start a new connection attempt within 1 reconnect period. (see Q-07)
- **FDS-OPC-06.7** When the service shuts down, the service shall close the session on the server.

### FDS-OPC-07 Application certificate · from URS-SEC-06, URS-SEC-03

- **FDS-OPC-07.1** If no application certificate exists before the first connection attempt, then the service shall create a self-signed application certificate.
- **FDS-OPC-07.2** The service shall create the application certificate with a 2048-bit RSA key.
- **FDS-OPC-07.3** The service shall create the application certificate with common name `Scada.OpcUaDeviceService` and a domain component equal to the host name.
- **FDS-OPC-07.4** The service shall identify itself with application URI `urn:`, followed by the host name, followed by `:Scada.OpcUaDeviceService`.
- **FDS-OPC-07.5** When the service container is re-created, the service shall present the same application certificate as before the re-creation.
- **FDS-OPC-07.6** The service shall create the application certificate with a validity period of 12 months. (see Q-28)
- **FDS-OPC-07.7** If the application certificate expires in less than 7 days or has expired, then the service shall create a new self-signed application certificate before the next connection attempt. (see Q-28)
- **FDS-OPC-07.8** While the application certificate expires in 30 days or less, the service shall log a warning with the expiry date once every 24 h. (see Q-28)

### FDS-OPC-08 Server trust · from URS-SEC-04, URS-SEC-05, URS-SEC-07

- **FDS-OPC-08.1** Where auto-accept is off, if the server certificate is not in the trusted list, then the service shall refuse the connection.
- **FDS-OPC-08.2** Where auto-accept is on, the service shall accept a server certificate that is not in the trusted list. (see Q-29)
- **FDS-OPC-08.3** When the service refuses a server certificate, the service shall add that certificate to the rejected list.
- **FDS-OPC-08.4** When a server certificate is in the trusted list, is within its validity period, is not revoked, and matches the endpoint host name, the service shall accept it.
- **FDS-OPC-08.5** If the endpoint host name does not match a host name in the server certificate, then the service shall refuse the connection.
- **FDS-OPC-08.6** When the service container is restarted, the service shall keep the trust lists unchanged.
- **FDS-OPC-08.7** If the server certificate is expired or not yet valid, then the service shall refuse the connection. (see Q-29)
- **FDS-OPC-08.8** If the server certificate is revoked, then the service shall refuse the connection. (see Q-29)

### FDS-OPC-09 Authentication · from URS-SEC-01, URS-SYS-05

- **FDS-OPC-09.1** Where the authentication mode is None, the service shall open an anonymous session.
- **FDS-OPC-09.2** Where the authentication mode is UserName, the service shall authenticate with the user name and password of the credential. (see Q-12)
- **FDS-OPC-09.3** Where the authentication mode is Certificate, the service shall authenticate with the user certificate from the credential's PKCS#12 file.
- **FDS-OPC-09.4** If the server rejects the user identity, then the service shall enter device state Faulted.
- **FDS-OPC-09.5** If the server rejects the user identity, then the service shall log the server status code.
- **FDS-OPC-09.6** If the credential's PKCS#12 file cannot be read, then the service shall enter device state Faulted.
- **FDS-OPC-09.7** If the password of the credential's PKCS#12 file is wrong, then the service shall enter device state Faulted.

### FDS-OPC-10 Data acquisition · from URS-SYS-09, URS-SYS-23

- **FDS-OPC-10.1** While the device is Connected, the service shall monitor all active tags through one subscription.
- **FDS-OPC-10.2** The service shall create the subscription with the configured publishing interval.
- **FDS-OPC-10.3** For each active tag, the service shall request a sampling interval equal to its scan rate.
- **FDS-OPC-10.4** When the device has connected or reconnected, the service shall publish the first value received for every active tag, regardless of deadband.
- **FDS-OPC-10.5** Where a monitored item queue size is configured, the service shall request that queue size from the server. (see Q-13)
- **FDS-OPC-10.6** Where a queue overflow policy of discard-oldest or discard-newest is configured, the service shall request that policy from the server. (see Q-13)
- **FDS-OPC-10.7** The service shall monitor each active tag at its tag address.

### FDS-OPC-11 Tag errors · from URS-SYS-05

- **FDS-OPC-11.1** If a tag address is not a valid NodeId, then the service shall publish that tag with Bad quality, the detection time as timestamp, and no value. (see Q-14)
- **FDS-OPC-11.2** If a tag address is not a valid NodeId, then the service shall log an entry at severity Error identifying the tag.
- **FDS-OPC-11.3** If a tag address is not a valid NodeId, then the service shall keep acquiring all other active tags.
- **FDS-OPC-11.4** If the server rejects the monitoring of a tag, then the service shall publish that tag with Bad quality, the detection time as timestamp, and no value. (see Q-14)
- **FDS-OPC-11.5** If the server rejects the monitoring of a tag, then the service shall log an entry at severity Error with the tag and the server status code.

### FDS-OPC-12 Quality and timestamps · from URS-SYS-05, URS-SYS-14, URS-SYS-16

- **FDS-OPC-12.1** When the server reports a Good status code for a value, the service shall assign quality Good.
- **FDS-OPC-12.2** When the server reports an Uncertain status code for a value, the service shall assign quality Uncertain.
- **FDS-OPC-12.3** When the server reports a status code that is neither Good nor Uncertain, the service shall assign quality Bad.
- **FDS-OPC-12.4** The service shall use the server source timestamp as the value timestamp.
- **FDS-OPC-12.5** If a value has no source timestamp, then the service shall use the server publish time as the value timestamp.
- **FDS-OPC-12.6** If the connection to the server is lost, then the service shall publish every active tag with Bad quality within 3 s after the loss. (see Q-14)
- **FDS-OPC-12.7** If the connection to the server is lost, then the service shall publish the resulting Bad values with the last server contact as timestamp. (see Q-14)

### FDS-OPC-13 Change filtering · from URS-SYS-09

- **FDS-OPC-13.1** While the quality of a tag is unchanged, if a numeric value differs from the last published value by less than the deadband, then the service shall not publish it. (see Q-30)
- **FDS-OPC-13.2** When a numeric value differs from the last published value of its tag by at least the deadband, the service shall publish it. (see Q-15, Q-30)
- **FDS-OPC-13.3** When a value and its quality equal the last published value and quality of its tag, the service shall not publish it.
- **FDS-OPC-13.4** When the quality of a tag changes, the service shall publish the value regardless of deadband.
- **FDS-OPC-13.5** When a non-numeric value differs from the last published value of its tag, the service shall publish it.

### FDS-OPC-14 Value conversion and scaling · from URS-DAQ-06, URS-DAQ-07

- **FDS-OPC-14.1** The service shall convert each value to the data type configured for its tag before publishing. (see Q-16)
- **FDS-OPC-14.2** If a value cannot be converted to the tag's data type, then the service shall publish that tag with Bad quality.
- **FDS-OPC-14.3** Where raw and scaled ranges are configured for a tag, the service shall scale the value linearly from the raw range to the scaled range. (see Q-02)
- **FDS-OPC-14.4** If RawMin equals RawMax for a tag, then the service shall publish that tag with Bad quality. (see Q-02)
- **FDS-OPC-14.5** If only one of the raw and scaled ranges is configured for a tag, then the service shall publish that tag with Bad quality. (see Q-02)
- **FDS-OPC-14.6** If a raw value lies outside the raw range, then the service shall scale it linearly from the raw range to the scaled range without clamping. (see Q-02)
- **FDS-OPC-14.7** If a value lies outside the range of its tag's data type, then the service shall publish that tag with Bad quality.
- **FDS-OPC-14.8** When the service converts a value to an integer data type, the service shall round half away from zero, for example 2.5 to 3 and −2.5 to −3.
- **FDS-OPC-14.9** If a value is a non-finite value, then the service shall publish that tag with Bad quality and no value.

### FDS-OPC-15 Publishing · from URS-SYS-09

- **FDS-OPC-15.1** When a tag value passes change filtering, the service shall publish a value-changed message to the message broker.
- **FDS-OPC-15.2** The value-changed message shall contain the tag identifier, value, quality, and value timestamp.
- **FDS-OPC-15.3** The value-changed message shall state the value timestamp in UTC.
- **FDS-OPC-15.4** While the message broker delays its acknowledgements by up to 10 s, the service shall keep accepting server notifications with no gap longer than 1 publishing interval. (see Q-17)
- ~~**FDS-OPC-15.5** While the message broker is unavailable, the service shall buffer up to 100,000 value-changed messages. (see Q-18)~~ Removed in 0.4.0 — owner decision 2026-12-10: during an outage the device is down too, so no data is buffered (Q-18 resolved).
- ~~**FDS-OPC-15.6** When the message broker becomes available again, the service shall publish the buffered value-changed messages. (see Q-18)~~ Removed in 0.4.0 — owner decision 2026-12-10: during an outage the device is down too, so no data is buffered (Q-18 resolved), replaced by FDS-OPC-15.8.
- ~~**FDS-OPC-15.7** If the buffer is full, then the service shall discard the oldest buffered value-changed message for each new one. (see Q-18)~~ Removed in 0.4.0 — owner decision 2026-12-10: during an outage the device is down too, so no data is buffered (Q-18 resolved).
- **FDS-OPC-15.8** When the message broker becomes available again, the service shall publish the current value of every active tag, regardless of change filtering.
- **FDS-OPC-15.9** If the value queue is full, then the service shall discard the oldest value in the value queue for each new value. (see Q-45, Q-47, Q-48)
- **FDS-OPC-15.10** When an overflow episode starts, the service shall log one entry at severity Warning naming the device and stating that values are being discarded.
- **FDS-OPC-15.11** While an overflow episode lasts, the service shall not log any further entry about discarded values.
- **FDS-OPC-15.12** When an overflow episode ends, the service shall log an entry at severity Warning naming the device and the number of values discarded during the episode. (see Q-46)

### FDS-OPC-16 Writing · from URS-SYS-06, URS-SYS-08, URS-SYS-18

- **FDS-OPC-16.1** When a write request for an Output tag is received from TagService, the service shall write the value to the tag address on the server.
- **FDS-OPC-16.2** If a write request targets a tag with read-only data access, then the service shall reject it without writing to the server.
- **FDS-OPC-16.3** When the service writes a value, the service shall convert it to the server data type of the tag address.
- ~~**FDS-OPC-16.4** When a write request is received, the service shall return the server status code or a rejection reason to the requester within 5000 ms. (see Q-19)~~ Removed in 0.6.0 — owner decision 2026-12-10: outcome unknown added as a third reply, replaced by FDS-OPC-16.15.
- **FDS-OPC-16.5** While the device is not Connected, if a write request is received, then the service shall reject it.
- **FDS-OPC-16.6** If a write request targets an unknown tag, then the service shall reject it without writing to the server.
- **FDS-OPC-16.7** If a write request targets a disabled tag, then the service shall reject it without writing to the server.
- **FDS-OPC-16.8** If a write value cannot be converted to the server data type, then the service shall reject the write request without writing to the server.
- **FDS-OPC-16.9** When several write requests target the same tag, the service shall write their values to the server in arrival order. (see Q-19)
- **FDS-OPC-16.10** If the request age of a write request is > 5000 ms, then the service shall reject it without writing to the server. (see Q-35)
- ~~**FDS-OPC-16.11** If the service has returned a timeout status for a write request, then the service shall not send that write to the server afterwards.~~ Removed in 0.6.0 — "timeout status" split into outcome unknown (sent write) and rejection (unsent write), replaced by FDS-OPC-16.16, 16.17, and 16.18.
- **FDS-OPC-16.12** If the connection is lost before a write completes, then the service shall not repeat the write after reconnecting.
- **FDS-OPC-16.13** If a write request targets an Input tag, then the service shall reject it without writing to the server. (see Q-19)
- **FDS-OPC-16.14** If a write value lies outside the range of the server data type, then the service shall reject the write request without writing to the server. (see Q-41)
- **FDS-OPC-16.15** When a write request is received, the service shall return the server status code, a rejection reason, or outcome unknown to the requester within the reply deadline. (see Q-19)
- **FDS-OPC-16.16** If a write request has not been sent to the server by the reply deadline, then the service shall reject it. (see Q-40)
- **FDS-OPC-16.17** If a write request has not been sent to the server by the reply deadline, then the service shall not send it to the server afterwards.
- **FDS-OPC-16.18** If the server has not returned a result for a sent write by the reply deadline, then the service shall return outcome unknown to the requester.
- **FDS-OPC-16.19** When a server result for a write arrives after the reply deadline, the service shall log it at severity Warning, naming the tag and the server status code.

### FDS-OPC-17 Device state · from URS-SYS-05, URS-DAQ-05

- **FDS-OPC-17.1** When the service starts, the service shall enter device state Stopped.
- **FDS-OPC-17.2** When a connection attempt starts, the service shall enter device state Connecting.
- **FDS-OPC-17.3** When the session and the subscription have been created, the service shall enter device state Connected.
- **FDS-OPC-17.4** When the connection is lost and reconnection is in progress, the service shall enter device state Reconnecting.
- **FDS-OPC-17.5** If the initial connection attempt fails, then the service shall enter device state Faulted.
- **FDS-OPC-17.6** If reconnection stopped, then the service shall enter device state Faulted.
- **FDS-OPC-17.7** When the session has been closed, the service shall enter device state Stopped.
- **FDS-OPC-17.8** If the settings are invalid, then the service shall enter device state Misconfigured.
- **FDS-OPC-17.9** If the configured device type is not OPC UA, then the service shall enter device state Misconfigured.
- **FDS-OPC-17.10** If the authentication mode requires a credential that is missing or incomplete, then the service shall enter device state Misconfigured. (see Q-08)
- **FDS-OPC-17.11** If loading the configuration fails, then the service shall enter device state Faulted.
- **FDS-OPC-17.12** While the device state is Misconfigured, the service shall not connect to the server.
- **FDS-OPC-17.13** While the device state is Misconfigured, when a valid configuration of an enabled device is loaded, the service shall enter device state Connecting. (see Q-42)

### FDS-OPC-18 Device state reporting · from URS-SYS-05

- **FDS-OPC-18.1** When the device state changes, the service shall log the previous and the new device state.
- **FDS-OPC-18.2** When the device state changes, the service shall publish a device state message within 1 s. (see Q-20)
- **FDS-OPC-18.3** While the service is running, the service shall publish a device state message at least every 1 s. (see Q-37)

### FDS-OPC-19 Error handling · from URS-SYS-10

- **FDS-OPC-19.1** If loading the configuration fails, then the service shall retry loading it after the reconnect period of the last loaded configuration, or 5000 ms if none was loaded.
- **FDS-OPC-19.2** If the settings are invalid, then the service shall retry loading the configuration after the reconnect period.
- **FDS-OPC-19.3** If loading or validating the configuration fails, then the service process shall keep running.
- **FDS-OPC-19.4** If closing the session fails, then the service shall log the error.
- **FDS-OPC-19.5** If closing the session fails during shutdown, then the service shall complete its shutdown with exit code 0. (see Q-21)
- **FDS-OPC-19.6** If processing or publishing one value fails, then the service shall continue processing and publishing the other values of the same and later notifications.

### FDS-OPC-20 Logging and health · from URS-SYS-10

- **FDS-OPC-20.1** The service shall write a structured log entry for every connection event.
- **FDS-OPC-20.2** The service shall write a structured log entry for every error.
- **FDS-OPC-20.3** The service shall log messages of the OPC UA communication stack only at severity Warning or higher.
- **FDS-OPC-20.4** The service shall report ready on the health check endpoint only while the device state is Connected. (see Q-22)
- **FDS-OPC-20.5** The service shall report live on the health check endpoint in every device state. (see Q-22)
- **FDS-OPC-20.6** The production configuration shipped with the service shall restart the container on failed liveness only, never on failed readiness. (see Q-22)

### FDS-OPC-21 Metrics and traces · from URS-DAQ-08

- **FDS-OPC-21.1** The service shall export the device state as an OpenTelemetry metric.
- **FDS-OPC-21.2** The service shall export the number of published values per second as an OpenTelemetry metric.
- **FDS-OPC-21.3** The service shall export the publish latency as an OpenTelemetry metric.
- **FDS-OPC-21.4** The service shall export the error count as an OpenTelemetry metric.
- **FDS-OPC-21.5** The service shall export one OpenTelemetry trace span per published batch of value-changed messages. (see Q-23)
- **FDS-OPC-21.6** The service shall export one OpenTelemetry trace span per write request. (see Q-23)

### FDS-OPC-22 Deployment and performance · from URS-SYS-09, URS-SYS-23

- **FDS-OPC-22.1** Each service instance shall serve exactly one device.
- **FDS-OPC-22.2** The service shall run as a container image.
- **FDS-OPC-22.3** On the reference host, the service shall publish every value change of 10,000 active tags changing once per second at deadband 0 and publishing interval 1000 ms. (see Q-24)
- **FDS-OPC-22.4** The service shall publish every value-changed message within 100 ms after receiving the server notification.
- **FDS-OPC-22.5** Where the publishing interval and every scan rate are ≤ 500 ms, the service shall get each value-changed message accepted by the message broker within 1.2 s after its source timestamp. (see Q-33, Q-34, Q-35)
- **FDS-OPC-22.6** On the reference host, 50 service instances with 200 active tags each, changing once per second, shall meet FDS-OPC-22.4. (see Q-24)
- **FDS-OPC-22.7** If the publishing interval or the scan rate of an active tag is > 500 ms, then the service shall log a warning naming the device or the tag. (see Q-32)

### FDS-OPC-23 Bad quality on loss and stop · from URS-SYS-05, URS-SYS-16

- ~~**FDS-OPC-23.1** When the device enters device state Faulted, Reconnecting, or Stopped, the service shall publish every active tag with Bad quality within 1 s.~~ Removed in 0.6.0 — device state Misconfigured added, replaced by FDS-OPC-23.6.
- **FDS-OPC-23.2** When a stop command is received, the service shall publish every active tag with Bad quality before closing the session.
- **FDS-OPC-23.3** When the service shuts down, the service shall publish every active tag with Bad quality before closing the session.
- **FDS-OPC-23.4** The service shall request a keep-alive interval of ≤ 1000 ms from the server. (see Q-38)
- **FDS-OPC-23.5** If no notification or keep-alive message has been received from the server for 2000 ms, then the service shall treat the connection to the server as lost. (see Q-14, Q-38)
- **FDS-OPC-23.6** When the device enters device state Faulted, Reconnecting, Stopped, or Misconfigured, the service shall publish every active tag with Bad quality within 1 s. (see Q-43)

### FDS-OPC-24 Insecure setting warnings · from URS-SEC-07

- **FDS-OPC-24.1** While auto-accept is on, when a connection attempt starts, the service shall log a warning naming the device and stating that auto-accept is on. (see Q-10, Q-39)
- **FDS-OPC-24.2** While the security mode is None, when a connection attempt starts, the service shall log a warning naming the device and stating that security mode None is set. (see Q-10, Q-39)

### FDS-OPC-25 UserName without protection, accepted security risk (owner decision 2026-12-10) · from URS-SEC-07

- **FDS-OPC-25.1** While the authentication mode is UserName and the security mode is None, when a connection attempt starts, the service shall log a warning naming the device. (see Q-12, Q-39)
- **FDS-OPC-25.2** The warning of FDS-OPC-25.1 shall state that the user name and password may cross the network unencrypted. (see Q-12)
- **FDS-OPC-25.3** Where the authentication mode is UserName and the security mode is None, the service shall treat the settings as valid. (see Q-12)

## Out of scope

- Storing configuration — owned by ManagementService.
- Live tag values, history, and alarms — owned by TagService, HistorianService, and AlarmService.
- OPC UA server functionality — the service is a client only.
- Events and alarms from the server — not acquired by this service.
- Browsing the server address space — tags are configured by address.
- Development environment and test plan — not functional behavior.
- Server redundancy and failover — each device points to one server endpoint.
- Trust-list management (moving certificates between the rejected and the trusted list) — an operator task outside the service.
- Method calls on the server — not needed to acquire or write tag values.
- Historical access to server data — history is owned by HistorianService.
- Keeping value changes that occur while the message broker is unavailable — owner decision 2026-12-10: during an outage the device is down too, so only the current values are published afterwards (FDS-OPC-15.8). Discarding from a full value queue while the broker is available but slow (FDS-OPC-15.9) is not outage buffering (see Q-47).
- Setting the tags of a device service that is down (crashed, host lost, or network lost) to Bad quality — done by the device service monitoring outside this service (see Q-37).
- Keeping the audit trail record of a write — the service does not know the user, so the requester's side records it.

## Open questions

- ~~**Q-01** @ivu — Groups 01, 02, 04, 07, 08, 09, 14, and 21 have no URS parent and need a data acquisition (DAQ) URS and a security (SEC) URS. Which URS items cover them? Default: write `docs/requirements/data-acquisition.urs.md` and `docs/requirements/security.urs.md`, register `DAQ` and `SEC`, and replace each "URS pending" with the URS IDs.~~ Resolved in 0.5.0 — owner decision 2026-12-10: default. The groups now name URS-DAQ and URS-SEC parents. Lines without a need behind them stay open in Q-28 (FDS-OPC-07.8) and Q-36 (FDS-OPC-21.5, 21.6).
- ~~**Q-02** @ivu — Does linear scaling belong in this service or in TagService? Default: TagService scales, and FDS-OPC-14.3 is removed here. If this service scales, what applies when RawMin equals RawMax, when only one of the raw and scaled ranges is configured, and when a raw value lies outside the raw range? Default: the first two make that tag Bad quality, and out-of-range values are scaled linearly without clamping.~~ Resolved in 0.5.0 — owner decision 2026-12-10: scaling stays in this service (FDS-OPC-14.3), with the defaults for the edge cases (FDS-OPC-14.4 … 14.6).
- **Q-03** @ivu — Is local configuration still allowed once ManagementService over HTTPS is available? Default: ManagementService is the only source in production, local configuration is allowed in development only.
- ~~**Q-04** @ivu — On a non-OPC UA device type, should the service exit or stay idle? Default: log an error, enter device state Faulted, and retry loading the configuration after the reconnect period.~~ Resolved in 0.6.0 — owner decision 2026-12-10: the service stays running in device state Misconfigured, not Faulted, and does not connect (FDS-OPC-17.9, 17.12). How it leaves Misconfigured is asked in Q-42.
- **Q-05** @ivu — Where are validation errors reported? Default: one Error-level log entry per validation error, and device state Misconfigured (FDS-OPC-17.8, owner decision 2026-12-10). Whether this satisfies "show" in URS-DAQ-05 is asked in Q-39.
- **Q-06** @ivu — Within what time must a configuration change take effect, and may a device change reconnect the session? Which device settings may change at runtime without reconnecting? Default: within 1 reconnect period; any device setting change may reconnect the session, and tag-only changes do not reconnect the session. Not blocking for now, but the owner may raise it to [BLOCKING].
- **Q-07** @ivu — How quickly must "reconnection stopped" be detected? Default: a new connection attempt starts within 1 reconnect period after reconnection stopped (FDS-OPC-06.6).
- **Q-08** @ivu — What must a missing-credential error contain, and which state follows? Default: device name and missing credential item (never the secret), and retry after the reconnect period. The following device state is Misconfigured (FDS-OPC-17.10, owner decision 2026-12-10). Is a missing password a credential error for UserName? Default: yes.
- **Q-09** @ivu — Is encryption at rest a duty of the service or of the secret store? Default: of the secret store; the service never persists credentials itself.
- ~~**Q-10** @ivu — Auto-accept and security mode None are "development only". Must the service enforce this outside development? Default: not enforced, but the service logs a warning at every connect while either is active.~~ Resolved in 0.5.0 — owner decision 2026-12-10: default, the service does not enforce secure settings and logs a warning at every connection attempt (FDS-OPC-24.1, 24.2). Whether this satisfies "show" in URS-SEC-07 is asked in Q-39.
- **Q-11** @ivu — Which security policy is used for the configured security mode? Default: the most secure policy the server offers for that mode.
- ~~**Q-12** @ivu — UserName authentication "should be used only with Sign or SignAndEncrypt". Must the service refuse UserName with security mode None? Default: treat the settings as invalid.~~ Resolved in 0.5.0 — owner decision 2026-12-10: UserName with security mode None is allowed, not invalid (FDS-OPC-25.3), as an accepted security risk. The service logs a warning at every connection attempt naming the device and stating that the user name and password may cross the network unencrypted (FDS-OPC-25.1, 25.2).
- **Q-13** @ivu — Are queue size and overflow policy per tag or per device, and what applies when unset? Default: per tag, server default when unset.
- ~~**Q-14** @ivu — Safety relevant (URS-SYS-05, 5 s end to end): (a) is a service budget of 3 s from the loss, leaving 2 s for the message broker, TagService, and the display, confirmed? Default: yes (FDS-OPC-12.6, 23.5). (b) Which timestamp do the Bad values after a connection loss carry? Default: the time of the last notification or keep-alive message received from the server. Tag errors (FDS-OPC-11.1, 11.4) keep the detection time.~~ Resolved in 0.5.0 — owner decision 2026-12-10: defaults. (a) The service budget is 3 s from the loss (FDS-OPC-12.6, 23.5 unchanged). (b) Bad values after a connection loss carry the last server contact (FDS-OPC-12.7), and tag errors keep the detection time (FDS-OPC-11.1, 11.4 unchanged).
- **Q-15** @ivu — How is filtering done when the deadband is 0 or unset, and for non-numeric values? Default: every value change is published.
- **Q-16** @ivu — How are arrays, structures, localized text, and date-time values converted? Default: arrays and structures give Bad quality, localized text becomes its text, date-time becomes a UTC timestamp.
- **Q-17** @ivu — What broker slowness must FDS-OPC-15.4 tolerate? Default: broker acknowledgements delayed by up to 10 s.
- ~~**Q-18** [BLOCKING] @ivu — Buffer limit, overflow policy, and order while the broker is unavailable? Default: 100,000 messages, discard oldest, publish in original order.~~ Resolved in 0.4.0 — owner decision 2026-12-10: "if we have an outage, the device is down too, no data". Nothing is buffered, FDS-OPC-15.5 … 15.7 are removed, and the current values are published when the broker returns (FDS-OPC-15.8).
- **Q-19** @ivu — Writes: timeout, treatment of writes to Input tags, and order of concurrent writes to the same tag? Default: a reply deadline of 5000 ms, writes to Input tags are rejected (FDS-OPC-16.13), and concurrent writes are processed in arrival order. Since 0.6.0 (owner decision 2026-12-10), a sent write without a server result at the reply deadline returns outcome unknown (FDS-OPC-16.18), and the status of an unsent write is asked in Q-40.
- **Q-20** @ivu — Over which channel and within which time is the device state published? Default: a device state message on the message broker within 1 s (FDS-OPC-18.2).
- **Q-21** @ivu — How must shutdown end when closing the session fails during shutdown (FDS-OPC-19.5)? Default: shutdown completes with exit code 0.
- **Q-22** @ivu — What makes the service healthy? Default: liveness while the process responds, readiness while the device state is Connected.
- **Q-23** @ivu — Which operations must produce traces? Default: one span per published batch and one per write request.
- **Q-24** @ivu — What is the pass criterion for 10,000 tags, on which reference host, and at which change rate? Default: FDS-OPC-22.4 holds and no value change is lost with deadband 0, on a host with 4 vCPU and 8 GB RAM, with every tag changing once per second. For URS-SYS-23 (FDS-OPC-22.6): what CPU and memory budget applies per service instance, and what is the maximum number of active tags per device? Default: ≤ 1 % average CPU of the reference host and ≤ 128 MB memory per instance with 200 active tags, and at most 1,000 active tags per device. With that maximum, FDS-OPC-22.3 must be reduced from 10,000 to 1,000 active tags.
- **Q-25** @ivu — `docs/requirements/README.md` now exists, but the area code `OPC` is not registered in it. Default: register `OPC` for the OPC UA device service. Not blocking for now, but the owner should consider [BLOCKING] because all IDs depend on the area code.
- ~~**Q-26** @ivu — Does the service connect automatically on process start or only after a start command, and does a start command override a disabled device? Default: it connects on start if the device is enabled, and start and stop commands override this until the next process start.~~ Resolved in 0.6.0 — owner decision 2026-12-10: the default is rejected. A device must be enabled before it can be started, and a start command never overrides a disabled device (FDS-OPC-01.4 unchanged, FDS-OPC-05.6 … 05.8). The unanswered part moves to Q-44.
- **Q-27** @ivu — Does an invalid tag (for example scan rate ≤ 0 ms or deadband < 0) make the whole device configuration invalid, or only that tag? Default: only that tag is published with Bad quality, as in FDS-OPC-11.1.
- **Q-28** @ivu — What is the application certificate lifetime, and when is it renewed? Default: 12 months, renewal 7 days before expiry (FDS-OPC-07.7), and a warning every 24 h from 30 days before expiry (FDS-OPC-07.8), so that the new certificate can be trusted on the server in time. FDS-OPC-07.8 has no URS need behind it until SEC Q-04 is decided.
- **Q-29** @ivu — Does auto-accept override a host name mismatch, an expired or not-yet-valid server certificate, or a revoked server certificate? Default: it does not, and auto-accept only overrides a missing trusted-list entry.
- **Q-30** @ivu — Does the deadband apply to the raw or to the scaled value? Default: the raw value.
- **Q-31** @ivu — Are tags with write-only data access excluded from monitoring? Default: excluded, and the term Active tag is narrowed accordingly.
- **Q-32** @ivu — Is a publishing interval or scan rate > 500 ms, which can break URS-SYS-09, rejected as invalid or only logged? Default: only logged as a warning (FDS-OPC-22.7).
- **Q-33** @ivu — Does a configured deadband relax URS-SYS-09 for the value changes it filters out? Default: yes, a deadband is a deliberate engineering choice.
- **Q-34** @ivu — Does the OPC UA server count as "the device" for URS-SYS-09, so that the polling delay of a gateway behind it is outside the product? Default: yes, and FDS-OPC-22.5 counts from the server source timestamp.
- **Q-35** @ivu — Request age (FDS-OPC-16.10) and freshness (FDS-OPC-22.5) compare clocks of different hosts. Which clock synchronization is assumed? Default: the requester, the service, and the server are synchronized to within 100 ms.
- **Q-36** @ivu — No URS need is behind the trace spans of FDS-OPC-21.5 and 21.6. Are they needed? Default: keep them as a diagnostic aid. URS-DAQ-08 does not cover them, because the default of DAQ Q-02 excludes timing records of single operations.
- **Q-37** @ivu — Which signal does the device service monitoring use to detect a silent service, and within what time? Default: the device state message as heartbeat (FDS-OPC-18.3), with detection after 3 s of silence. The liveness result (FDS-OPC-20.5) is the alternative.
- **Q-38** @ivu — Are a keep-alive interval of ≤ 1000 ms (FDS-OPC-23.4) and a silence limit of 2000 ms (FDS-OPC-23.5) acceptable, and what applies if the server revises the keep-alive interval above 1000 ms? Default: yes, and the service logs a warning with the revised value.
- **Q-39** @ivu — URS-DAQ-05 and URS-SEC-07 require that configuration errors and insecure options are shown to the user, while this service only logs them (Q-05, FDS-OPC-24, 25). Does a log entry plus the device state satisfy "shown"? Default: yes. Note that the defaults of DAQ Q-01 and SEC Q-03 ask for display with the status of the affected device, not only in a log file.
- **Q-40** @ivu — Which reply does the requester get for a write request that has not been sent to the server by the reply deadline? Default: a rejection with reason timeout (FDS-OPC-16.16), because the value was certainly not written.
- **Q-41** @ivu — Does rounding half away from zero (FDS-OPC-14.8) also apply when a write value is converted to an integer server data type? Default: yes, and a matching line is added to group 16.
- **Q-42** @ivu — How does the service leave device state Misconfigured? (a) Which state follows when the valid configuration is of a disabled device? (b) Does the service retry loading the configuration and the credential after the reconnect period for every Misconfigured cause, as FDS-OPC-19.2 does for invalid settings? Default: (a) Stopped, (b) yes.
- **Q-43** @ivu — Which tags does FDS-OPC-23.6 publish with Bad quality when the device enters Misconfigured and no tag list can be parsed? Default: the active tags of the last valid configuration, and none if no valid configuration was loaded since process start.
- **Q-44** @ivu — Carried over from Q-26: does the service connect automatically on process start or only after a start command, and how long does a stop command keep the device stopped? Default: it connects on process start if the device is enabled, and a stop command keeps it stopped until the next start command or process start.
- **Q-45** @ivu — After an overflow episode, does the service publish the current value of every active tag, regardless of change filtering, so that consumers do not keep a value whose change was discarded? Default: yes, as in FDS-OPC-15.8, and a matching line is added to group 15.
- **Q-46** @ivu — When does an overflow episode end, and at which severity is the end entry logged (FDS-OPC-15.12)? Default: at the first new value that enters the value queue without a discard, logged at severity Warning. A queue that hovers at full may then log one start and one end entry per few values, so a hysteresis (for example, end when the value queue is at most 50 % full) is the alternative.
- **Q-47** @ivu — The value queue serves broker slowness, not outage buffering, which Q-18 ruled out. What happens to the value queue when the message broker becomes unavailable? Default: the service empties it without publishing its values and queues no values until the broker is available again, then FDS-OPC-15.8 applies. Discarding at outage start counts as no overflow episode.
- **Q-48** @ivu — Must the value queue be large enough that no value is discarded while the broker delays acknowledgements as in FDS-OPC-15.4, at the load of FDS-OPC-22.3? Default: yes, so the value queue must hold at least 10 s of values at 10,000 value changes per second, and a matching line is added to group 15.

## Changelog

- 0.1.0 2026-12-07 @ivu — Initial free-form draft (old IDs OPC-CFG-01 … OPC-NFR-04, with implementation status marks).
- 0.2.0 2026-12-09 @ivu — Converted to kit format: one-line EARS requirements under groups FDS-OPC-01 … 22, design and implementation-status content removed for a future SDS, ambiguities moved to Open questions.
- 0.3.0 2026-12-09 @ivu — Applied spec review (drafted by fds-writer): fixed contradictions in 05.1, 08.1, 08.4, 13.1, 17.5, 19.1, added failure lines in groups 02, 07, 08, 09, 16, wrote Open-question defaults into lines, added Terms, Out-of-scope items, and Q-26 … Q-31, removed the traceability note (covered by Q-01). 0.1.0 IDs retired, not mapped.
- 0.4.0 2026-12-10 @ivu — Traced to `system.urs.md` (drafted by fds-writer): applied owner decisions of 2026-12-10 (no outage buffering, so 15.5 … 15.7 struck and Q-18 resolved, and external monitoring of a down service), added lines for URS-SYS-05, 08, 09, 18, and 23 (07.8, 15.8, 16.10 … 16.13, 18.3, 20.6, 22.5 … 22.7, group 23), reworded 03.3, 07.7, 12.6, 16.4, and 22.4, named URS-SYS parents, narrowed Q-01, updated Q-14, Q-19, Q-24, Q-25, and Q-28, added Q-32 … Q-38, and removed the term Buffer.
- 0.5.0 2026-12-10 @ivu — Applied owner decisions of 2026-12-10 (drafted by fds-writer): resolved Q-01 (DAQ and SEC parents named for groups 01, 02, 04, 07, 08, 09, 14, and 21), Q-02 (scaling stays here, added 14.4 … 14.6), Q-10 (warnings, added group 24), Q-12 (UserName with security mode None allowed as an accepted security risk, added group 25), and Q-14 (3 s budget confirmed, added 12.7). Added the term Last server contact and Q-39, and added notes to Q-05, Q-28, and Q-36.
- 0.6.0 2026-12-10 @ivu — Applied owner decisions of 2026-12-10 on SDS questions Q-02, Q-23, Q-24, Q-26, and Q-27 (drafted by fds-writer): added device state Misconfigured (17.8 … 17.13, 23.6 replaces 23.1, URS-DAQ-05 added to group 17), start command never overrides a disabled device (05.6 … 05.8, 05.8 replaces 05.3), struck 03.6 and 03.7 as duplicates of the defaults, added out-of-range and rounding lines (14.7, 14.8, 16.14), added outcome unknown and late write results (16.15 … 16.19, replacing 16.4 and 16.11). Added the terms Reply deadline and Outcome unknown. Resolved Q-04 and Q-26, updated Q-05, Q-08, and Q-19, added Q-40 … Q-44, and pointed 05.5 to Q-44.
- 0.7.0 2026-12-10 @ivu — Applied owner decisions of 2026-12-10 (drafted by fds-writer): a non-finite value gives Bad quality and no value (14.9), and a full value queue discards the oldest value with one Warning per overflow episode and a count of discarded values at its end (15.9 … 15.12). Added the terms Non-finite value, Value queue, and Overflow episode, added Q-45 … Q-48, and noted in Out of scope that a full value queue is not outage buffering.
