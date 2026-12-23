---
title: OPC UA device service
level: FDS
area: OPC
project: Scada.OpcUaDeviceService
parents: [URS-SYS-05, URS-SYS-06, URS-SYS-08, URS-SYS-09, URS-SYS-10, URS-SYS-12, URS-SYS-14, URS-SYS-16, URS-SYS-18, URS-SYS-23, URS-DAQ-01, URS-DAQ-02, URS-DAQ-03, URS-DAQ-04, URS-DAQ-05, URS-DAQ-06, URS-DAQ-07, URS-DAQ-08, URS-DAQ-09, URS-DAQ-10, URS-DAQ-11, URS-ALM-03, URS-ALM-09, URS-EVT-01, URS-SEC-01, URS-SEC-02, URS-SEC-03, URS-SEC-04, URS-SEC-05, URS-SEC-06, URS-SEC-07]
status: In Review
owner: "@ivu"
version: 0.28.0
last_updated: 2026-12-23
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
- **Settings:** the device's endpoint URL, security mode, publishing interval, session timeout, reconnect period, silence limit, authentication mode, and auto-accept option.
- **Security mode:** one of None, Sign, or SignAndEncrypt.
- **Authentication mode:** one of None (anonymous), UserName, or Certificate.
- **Reconnect period:** the configured delay between connection attempts of a device.
- **Active tag:** an enabled tag of type Input or Output assigned to the device.
- **Tag address:** the OPC UA NodeId of a tag, for example `ns=3;s=Tank01.Level`.
- **Server data type:** the data type that the server reports for the node at a tag address.
- **Scan rate:** the per-tag sampling interval in ms requested from the server.
- **Queue size** [PROPOSED]**:** the device setting for the number of values the server keeps for each monitored tag of the device between two publishes.
- **Queue overflow policy** [PROPOSED]**:** the device setting for whether the server discards the oldest or the newest queued value when the queue of a monitored tag is full.
- **Credential:** a user name and password, or a PKCS#12 (.pfx) file holding a user certificate with private key and its password.
- **Credential reference:** the identifier in the device configuration by which the service finds the device's credential in the secret store.
- **Incomplete credential:** a credential that lacks an item its authentication mode requires, for example the password for UserName.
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
- **Overflow episode:** the period from the first value discarded because the value queue is full until the value queue is at most 50 % full.
- **Raw and scaled ranges:** the configured RawMin to RawMax and ScaledMin to ScaledMax of a tag, used for linear scaling.
- **Structure:** an OPC UA structure value, of a standard OPC UA structure type or of a type the server defines.
- **Publish latency:** the time from receiving a server notification to the message broker accepting the resulting value-changed message.
- **Sub-500 ms configuration:** a device whose publishing interval and every scan rate are ≤ 500 ms.
- **Keep-alive message:** the message the server sends on the subscription when it has no notification to send.
- **Keep-alive interval:** the longest time the server waits without a notification before it sends a keep-alive message.
- **Silence limit** [PROPOSED]**:** the per-device setting for the longest time without a notification or keep-alive message from the server before the service treats the connection as lost.
- **Last server contact:** the time at which the service last received a notification or keep-alive message from the server.
- **Write request** [PROPOSED]**:** a request-response message from TagService asking to write a value to an Output tag.
- **Request timestamp** [PROPOSED]**:** the UTC time, stated in a write request, at which the requester created it.
- **Request age:** the time from the request timestamp to the service receiving the write request (see Q-35).
- **Reply deadline:** 5000 ms after the service receives a write request.
- **Outcome unknown** [PROPOSED]**:** a write status, distinct from every rejection, telling the requester that the value may or may not have been written to the server.
- **Configuration change message** [PROPOSED]**:** a "Device config changed" or "Tag config changed" message from ManagementService.
- **Start command, stop command** [PROPOSED]**:** messages from ManagementService that start or stop the device.
- **Device state:** one of Stopped (session closed on purpose), Connecting (establishing or re-establishing a connection), Connected (receiving data), Faulted (no working connection because of a fault listed in FDS-OPC-09 or 17.23, the service retries), or Misconfigured (configuration invalid, no connection until a valid configuration is received).
- **System alarm:** as in [alarms.urs.md](../../../../docs/requirements/alarms.urs.md). The service knows two causes, configuration error and configuration change not applied.
- **Alarm store, Alarm change record, Alarm queue, Event queue, Event record:** as in [companion-interfaces.fds.md](companion-interfaces.fds.md).
- **Connection event:** the start or the outcome of one connection attempt, whether or not the device state changes.
- **Device state message** [PROPOSED]**:** a message announcing the current device state to ManagementService and the UI.
- **Health check endpoint** [PROPOSED]**:** an endpoint that container orchestration polls to check the service.
- **Error count:** the number of log entries at severity Error that the service has written since its process started.
- **Reference host:** the machine on which performance requirements are tested, with 4 vCPU and 8 GB RAM.
- **Production, development** [PROPOSED]**:** the two environments in which the service runs, selected by the deployment.

## Requirements

### FDS-OPC-01 Configuration loading · from URS-DAQ-01, URS-DAQ-02, URS-DAQ-03, URS-DAQ-04

- **FDS-OPC-01.1** When the service starts, the service shall load the device configuration and the configuration of the device's tags.
- **FDS-OPC-01.2** The service shall obtain the device and tag configuration from ManagementService over HTTPS.
- **FDS-OPC-01.3** If the configured device type is not OPC UA, then the service shall not connect to any server. (see Q-04)
- **FDS-OPC-01.4** While the device is disabled, the service shall not connect to the server.
- **FDS-OPC-01.5** The service shall monitor only active tags.
- **FDS-OPC-01.6** [PROPOSED] While the service runs in production, the service shall not load configuration from any source other than ManagementService.
- **FDS-OPC-01.7** [PROPOSED] Where local configuration is provided and the service runs in development, the service shall load the device and tag configuration from it.

### FDS-OPC-02 Settings validation · from URS-DAQ-05, URS-SYS-05

- **FDS-OPC-02.1** If the endpoint URL is not an absolute URL with scheme `opc.tcp`, `https`, `opc.https`, or `opc.wss`, then the service shall treat the settings as invalid.
- **FDS-OPC-02.2** If the security mode is not None, Sign, or SignAndEncrypt, then the service shall treat the settings as invalid.
- **FDS-OPC-02.3** If the publishing interval is ≤ 0 ms, then the service shall treat the settings as invalid.
- **FDS-OPC-02.4** If the session timeout is ≤ 0 ms, then the service shall treat the settings as invalid.
- **FDS-OPC-02.5** If the settings are invalid, then the service shall report every validation error found, not only the first.
- **FDS-OPC-02.6** If the device configuration cannot be parsed, then the service shall treat the settings as invalid.
- **FDS-OPC-02.7** If the reconnect period is ≤ 0 ms, then the service shall treat the settings as invalid.
- **FDS-OPC-02.8** If the authentication mode is not None, UserName, or Certificate, then the service shall treat the settings as invalid.
- **FDS-OPC-02.9** If the scan rate of a tag is ≤ 0 ms, then the service shall publish that tag with Bad quality.
- **FDS-OPC-02.10** If the deadband of a tag is < 0, then the service shall publish that tag with Bad quality.
- **FDS-OPC-02.11** If a tag is invalid, then the service shall treat the settings and every other tag as valid.
- **FDS-OPC-02.12** If the silence limit is ≤ 1000 ms, the shortest keep-alive interval requested in FDS-OPC-23.9, then the service shall treat the settings as invalid.
- **FDS-OPC-02.13** If the silence limit is ≤ 2 × the publishing interval, then the service shall treat the settings as invalid.

### FDS-OPC-03 Configuration defaults · from URS-SYS-09

- **FDS-OPC-03.1** Where no reconnect period is configured, the service shall use a reconnect period of 5000 ms.
- **FDS-OPC-03.2** Where no security mode is configured, the service shall use security mode SignAndEncrypt.
- **FDS-OPC-03.3** Where no publishing interval is configured, the service shall use a publishing interval of 500 ms.
- **FDS-OPC-03.4** Where no session timeout is configured, the service shall use a session timeout of 60000 ms.
- **FDS-OPC-03.5** Where auto-accept is not configured, the service shall treat auto-accept as off.
- **FDS-OPC-03.8** Where no silence limit is configured, the service shall use a silence limit of 2000 ms.
- ~~**FDS-OPC-03.6** The production configuration shipped with the service shall set security mode SignAndEncrypt. (see Q-10)~~ Removed in 0.6.0 — duplicates FDS-OPC-03.2.
- ~~**FDS-OPC-03.7** The production configuration shipped with the service shall set auto-accept off. (see Q-10)~~ Removed in 0.6.0 — duplicates FDS-OPC-03.5.

### FDS-OPC-04 Credentials · from URS-SEC-01, URS-SEC-02, URS-DAQ-05

- **FDS-OPC-04.1** Where the authentication mode is UserName or Certificate, the service shall read the credential from the secret store by the device's credential reference.
- **FDS-OPC-04.2** The service shall not read credentials from the device settings.
- **FDS-OPC-04.3** The service shall not write any password, private key, or certificate password to its logs.
- **FDS-OPC-04.4** The service shall not write credentials to persistent storage.
- **FDS-OPC-04.5** If the authentication mode requires a credential that is missing or incomplete, then the service shall report an error naming the device and the missing credential item.
- **FDS-OPC-04.6** If the authentication mode is UserName and the password is missing, then the service shall treat the credential as incomplete.
- **FDS-OPC-04.7** If a credential is missing or incomplete, then the service shall retry reading it after 1 reconnect period.
- **FDS-OPC-04.8** The error of FDS-OPC-04.5 shall not contain any password, private key, or certificate password.

### FDS-OPC-05 Runtime configuration and control · from URS-SYS-12

- **FDS-OPC-05.1** When a device configuration change message is received, the service shall apply the new device configuration within 1 reconnect period without restarting its process, unless reloading fails (FDS-OPC-05.9).
- **FDS-OPC-05.2** When a tag configuration change message is received, the service shall apply the new tag configuration within 1 reconnect period without reconnecting the session, unless reloading fails (FDS-OPC-05.9).
- ~~**FDS-OPC-05.3** When a start command is received from ManagementService, the service shall start connecting the device.~~ Removed in 0.6.0 — replaced by FDS-OPC-05.8.
- **FDS-OPC-05.4** When a stop command is received from ManagementService, the service shall close the session.
- **FDS-OPC-05.5** While the device is stopped by a stop command, the service shall not connect to the server. (see Q-44)
- **FDS-OPC-05.6** While the device is disabled, when a start command is received, the service shall not connect to the server.
- **FDS-OPC-05.7** While the device is disabled, when a start command is received, the service shall log a warning naming the device.
- **FDS-OPC-05.8** While the device is enabled and not in device state Misconfigured, when a start command is received from ManagementService, the service shall start connecting the device.
- **FDS-OPC-05.9** If reloading the configuration fails while the service has a loaded configuration, then the service shall keep its device state and keep acquiring values with the loaded configuration.
- **FDS-OPC-05.10** When a device configuration change message is received, the service shall close the session only after the new configuration has been loaded successfully.

### FDS-OPC-06 Connection and session · from URS-SYS-10, URS-SYS-12

- **FDS-OPC-06.1** The service shall connect to the configured endpoint URL with the configured security mode. (see Q-11)
- **FDS-OPC-06.2** The service shall request the configured session timeout from the server.
- **FDS-OPC-06.3** The service shall name the session `Scada.` followed by the device name.
- **FDS-OPC-06.4** If the connection to the server is lost, then the service shall retry connecting with the reconnect period between attempts, without a limit on the number of attempts.
- **FDS-OPC-06.5** If the initial connection attempt fails, then the service shall retry connecting after the reconnect period, without a limit on the number of attempts.
- ~~**FDS-OPC-06.6** If reconnection stopped, then the service shall start a new connection attempt within 1 reconnect period.~~ Removed in 0.18.0 — owner decision 2026-12-16, the service never stops reconnecting.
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
- ~~**FDS-OPC-10.5** Where a monitored item queue size is configured, the service shall request that queue size from the server. (see Q-13)~~ Removed in 0.9.0 — replaced by FDS-OPC-10.8, queue size is per device.
- ~~**FDS-OPC-10.6** Where a queue overflow policy of discard-oldest or discard-newest is configured, the service shall request that policy from the server. (see Q-13)~~ Removed in 0.9.0 — replaced by FDS-OPC-10.9, policy is per device.
- **FDS-OPC-10.7** The service shall monitor each active tag at its tag address.
- **FDS-OPC-10.8** Where a queue size is configured for the device, the service shall request that queue size from the server for every active tag.
- **FDS-OPC-10.9** Where a queue overflow policy of discard-oldest or discard-newest is configured for the device, the service shall request that policy from the server for every active tag.
- **FDS-OPC-10.10** Where no queue size is configured for the device, the service shall not request a queue size, so that the server default applies.
- **FDS-OPC-10.11** Where no queue overflow policy is configured for the device, the service shall not request a policy, so that the server default applies.

### FDS-OPC-11 Tag errors · from URS-SYS-05

- **FDS-OPC-11.1** If a tag address is not a valid NodeId, then the service shall publish that tag with Bad quality, the detection time as timestamp, and no value. (see Q-14)
- **FDS-OPC-11.2** If a tag address is not a valid NodeId, then the service shall log an entry at severity Error identifying the tag.
- **FDS-OPC-11.3** If a tag address is not a valid NodeId, then the service shall keep acquiring all other active tags.
- **FDS-OPC-11.4** If the server rejects the monitoring of a tag, then the service shall publish that tag with Bad quality, the detection time as timestamp, and no value. (see Q-14)
- **FDS-OPC-11.5** If the server rejects the monitoring of a tag, then the service shall log an entry at severity Error with the tag and the server status code.
- **FDS-OPC-11.6** When the subscription is created, the service shall publish each tag that is invalid under FDS-OPC-02.9, 02.10, 14.4, or 14.5 with Bad quality, the detection time as timestamp, and no value.
- **FDS-OPC-11.7** The service shall not monitor a tag that is invalid under FDS-OPC-02.9, 02.10, 14.4, or 14.5.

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
- **FDS-OPC-13.2** When a numeric value differs from the last published value of its tag by at least the deadband, the service shall publish it. (see Q-30)
- **FDS-OPC-13.3** When a value and its quality equal the last published value and quality of its tag, the service shall not publish it.
- **FDS-OPC-13.4** When the quality of a tag changes, the service shall publish the value regardless of deadband.
- **FDS-OPC-13.5** When a non-numeric value differs from the last published value of its tag, the service shall publish it.
- **FDS-OPC-13.6** While the deadband of a tag is 0 or not configured, the service shall publish every value change of that tag.

### FDS-OPC-14 Value conversion and scaling · from URS-DAQ-06, URS-DAQ-07

- **FDS-OPC-14.1** The service shall convert each value to the data type configured for its tag before publishing.
- **FDS-OPC-14.2** If a value cannot be converted to the tag's data type, then the service shall publish that tag with Bad quality.
- **FDS-OPC-14.3** Where raw and scaled ranges are configured for a tag, the service shall scale the value linearly from the raw range to the scaled range. (see Q-02)
- **FDS-OPC-14.4** If RawMin equals RawMax for a tag, then the service shall publish that tag with Bad quality. (see Q-02)
- **FDS-OPC-14.5** If only one of the raw and scaled ranges is configured for a tag, then the service shall publish that tag with Bad quality. (see Q-02)
- **FDS-OPC-14.6** If a raw value lies outside the raw range, then the service shall scale it linearly from the raw range to the scaled range without clamping. (see Q-02)
- **FDS-OPC-14.7** If a value lies outside the range of its tag's data type, then the service shall publish that tag with Bad quality.
- **FDS-OPC-14.8** When the service converts a value to an integer data type, the service shall round half away from zero, for example 2.5 to 3 and −2.5 to −3.
- **FDS-OPC-14.9** If a value is a non-finite value, then the service shall publish that tag with Bad quality and no value.
- **FDS-OPC-14.10** If a value becomes non-finite after scaling, then the service shall publish that tag with Bad quality and no value.
- ~~**FDS-OPC-14.11** If a value is an array, then the service shall publish that tag with Bad quality.~~ Removed in 0.19.0 — owner decision 2026-12-16, arrays and structures are supported (14.17).
- ~~**FDS-OPC-14.12** If a value is a structure, then the service shall publish that tag with Bad quality.~~ Removed in 0.19.0 — owner decision 2026-12-16, arrays and structures are supported (14.18).
- **FDS-OPC-14.13** When a value is localized text, the service shall use its text as the value.
- **FDS-OPC-14.14** When a value is a date-time, the service shall convert it to a UTC timestamp.
- **FDS-OPC-14.15** If only some of RawMin, RawMax, ScaledMin, and ScaledMax are configured for a tag, then the service shall treat the tag as in FDS-OPC-14.5.
- **FDS-OPC-14.16** If a localized text is empty or has no text, then the service shall publish an empty string as the value, not null.
- **FDS-OPC-14.17** When a value is an array, the service shall publish it as a JSON array of its elements.
- **FDS-OPC-14.18** When a value is a structure, the service shall publish it as a JSON object with one member per structure field, named as the field.
- **FDS-OPC-14.19** The service shall read a structure of a type defined in the server without a type definition configured in the service.
- **FDS-OPC-14.20** When a structure contains a structure or an array, the service shall publish it nested inside the JSON object in the same way.
- **FDS-OPC-14.21** When a value is an array of structures, the service shall publish it as a JSON array of JSON objects.
- **FDS-OPC-14.22** Where the data type of a tag is Json [PROPOSED], the service shall publish its array or structure value as JSON without the conversion of FDS-OPC-14.1.
- **FDS-OPC-14.23** If raw and scaled ranges are configured for a tag with an array or structure value, then the service shall publish that tag with Bad quality.
- **FDS-OPC-14.24** If a structure of a tag cannot be converted to JSON, then the service shall log one Warning naming the tag, once per tag per service run.

### FDS-OPC-15 Publishing · from URS-SYS-09

- **FDS-OPC-15.1** When a tag value passes change filtering, the service shall publish a value-changed message to the message broker.
- **FDS-OPC-15.2** The value-changed message shall contain the tag identifier, value, quality, and value timestamp.
- **FDS-OPC-15.3** The value-changed message shall state the value timestamp in UTC.
- **FDS-OPC-15.4** While the message broker delays its acknowledgements by up to 10 s, the service shall keep accepting server notifications with no gap longer than 1 publishing interval.
- ~~**FDS-OPC-15.5** While the message broker is unavailable, the service shall buffer up to 100,000 value-changed messages. (see Q-18)~~ Removed in 0.4.0 — no outage buffering.
- ~~**FDS-OPC-15.6** When the message broker becomes available again, the service shall publish the buffered value-changed messages. (see Q-18)~~ Removed in 0.4.0 — replaced by FDS-OPC-15.8.
- ~~**FDS-OPC-15.7** If the buffer is full, then the service shall discard the oldest buffered value-changed message for each new one. (see Q-18)~~ Removed in 0.4.0 — no outage buffering.
- **FDS-OPC-15.8** When the message broker becomes available again, the service shall publish the current value of every active tag, regardless of change filtering.
- **FDS-OPC-15.9** If the value queue is full, then the service shall discard the oldest value in the value queue for each new value. (see Q-45, Q-47)
- **FDS-OPC-15.10** When an overflow episode starts, the service shall log one entry at severity Warning naming the device and stating that values are being discarded.
- **FDS-OPC-15.11** While an overflow episode lasts, the service shall not log any further entry about discarded values.
- **FDS-OPC-15.12** When an overflow episode ends, the service shall log an entry at severity Warning naming the device and the number of values discarded during the episode.
- **FDS-OPC-15.13** The value queue shall hold 100,000 values.

### FDS-OPC-16 Writing · from URS-SYS-06, URS-SYS-08, URS-SYS-18

- **FDS-OPC-16.1** When a write request for an Output tag is received from TagService, the service shall write the value to the tag address on the server.
- **FDS-OPC-16.2** If a write request targets a tag with read-only data access, then the service shall reject it without writing to the server.
- **FDS-OPC-16.3** When the service writes a value, the service shall convert it to the server data type of the tag address.
- ~~**FDS-OPC-16.4** When a write request is received, the service shall return the server status code or a rejection reason to the requester within 5000 ms. (see Q-19)~~ Removed in 0.6.0 — replaced by FDS-OPC-16.15.
- **FDS-OPC-16.5** While the device is not Connected, if a write request is received, then the service shall reject it.
- **FDS-OPC-16.6** If a write request targets an unknown tag, then the service shall reject it without writing to the server.
- **FDS-OPC-16.7** If a write request targets a disabled tag, then the service shall reject it without writing to the server.
- **FDS-OPC-16.8** If a write value cannot be converted to the server data type, then the service shall reject the write request without writing to the server.
- **FDS-OPC-16.9** When several write requests target the same tag, the service shall write their values to the server in arrival order.
- **FDS-OPC-16.10** If the request age of a write request is > 5000 ms, then the service shall reject it without writing to the server. (see Q-35)
- ~~**FDS-OPC-16.11** If the service has returned a timeout status for a write request, then the service shall not send that write to the server afterwards.~~ Removed in 0.6.0 — replaced by FDS-OPC-16.16 … 16.18.
- **FDS-OPC-16.12** If the connection is lost before a write completes, then the service shall not repeat the write after reconnecting.
- **FDS-OPC-16.13** If a write request targets an Input tag, then the service shall reject it without writing to the server.
- **FDS-OPC-16.14** If a write value lies outside the range of the server data type, then the service shall reject the write request without writing to the server. (see Q-41)
- **FDS-OPC-16.15** When a write request is received, the service shall return the server status code, a rejection reason, or outcome unknown to the requester within the reply deadline.
- **FDS-OPC-16.16** If a write request has not been sent to the server by the reply deadline, then the service shall reject it. (see Q-40)
- **FDS-OPC-16.17** If a write request has not been sent to the server by the reply deadline, then the service shall not send it to the server afterwards.
- **FDS-OPC-16.18** If the server has not returned a result for a sent write by the reply deadline, then the service shall return outcome unknown to the requester.
- **FDS-OPC-16.19** When a server result for a write arrives after the reply deadline, the service shall log it at severity Warning, naming the tag and the server status code.
- **FDS-OPC-16.20** When the service converts a write value to an integer server data type, the service shall round half away from zero, for example 2.5 to 3 and −2.5 to −3. (see Q-41)
- **FDS-OPC-16.21** When the connection to the message broker is restored, the service shall receive write requests again within 30 s.

### FDS-OPC-17 Device state · from URS-SYS-05, URS-DAQ-05, URS-DAQ-09

- **FDS-OPC-17.1** When the service starts, the service shall enter device state Stopped.
- **FDS-OPC-17.2** When a connection attempt starts, the service shall enter device state Connecting.
- **FDS-OPC-17.3** When the session and the subscription have been created, the service shall enter device state Connected.
- ~~**FDS-OPC-17.4** When the connection is lost and reconnection is in progress, the service shall enter device state Reconnecting.~~ Removed in 0.18.0 — owner decision 2026-12-16, state Reconnecting is dropped, replaced by FDS-OPC-17.24.
- ~~**FDS-OPC-17.5** If the initial connection attempt fails, then the service shall enter device state Faulted.~~ Removed in 0.18.0 — owner decision 2026-12-16, replaced by FDS-OPC-17.25.
- ~~**FDS-OPC-17.6** If reconnection stopped, then the service shall enter device state Faulted.~~ Removed in 0.18.0 — owner decision 2026-12-16, the service never stops reconnecting.
- ~~**FDS-OPC-17.7** When the session has been closed, the service shall enter device state Stopped.~~ Removed in 0.11.0 — replaced by FDS-OPC-17.14 … 17.17.
- **FDS-OPC-17.8** If the settings are invalid, then the service shall enter device state Misconfigured.
- **FDS-OPC-17.9** If the configured device type is not OPC UA, then the service shall enter device state Misconfigured.
- **FDS-OPC-17.10** If the authentication mode requires a credential that is missing or incomplete, then the service shall enter device state Misconfigured.
- ~~**FDS-OPC-17.11** If loading the configuration fails, then the service shall enter device state Faulted.~~ Removed in 0.14.0 — replaced by FDS-OPC-17.23, 05.9.
- **FDS-OPC-17.12** While the device state is Misconfigured, the service shall not connect to the server.
- ~~**FDS-OPC-17.13** While the device state is Misconfigured, when a valid configuration of an enabled device is loaded, the service shall enter device state Connecting.~~ Removed in 0.11.0 — replaced by FDS-OPC-17.18, 17.19.
- **FDS-OPC-17.14** When the session has been closed because of a stop command or a shutdown, the service shall enter device state Stopped.
- **FDS-OPC-17.15** When the session has been closed because a device configuration change needs a new session, the service shall enter device state Stopped, and the next connection attempt enters Connecting (FDS-OPC-17.2).
- ~~**FDS-OPC-17.16** If the service closes the session because of server silence (FDS-OPC-23.7), then the service shall be in device state Faulted until the next connection attempt enters Connecting.~~ Removed in 0.18.0 — owner decision 2026-12-16, silence is a lost connection, replaced by FDS-OPC-17.26.
- ~~**FDS-OPC-17.17** While the service closes the remaining session after reconnection stopped, the service shall stay in device state Faulted until the next connection attempt enters Connecting.~~ Removed in 0.18.0 — owner decision 2026-12-16, the service never stops reconnecting.
- **FDS-OPC-17.18** While the device state is Misconfigured and no stop command is in force, when a valid configuration of an enabled device is loaded, the service shall enter device state Connecting.
- **FDS-OPC-17.19** While the device state is Misconfigured and a stop command is in force, when a valid configuration of an enabled device is loaded, the service shall enter device state Stopped.
- **FDS-OPC-17.20** While the device state is Misconfigured, when a valid configuration of a disabled device is loaded, the service shall enter device state Stopped.
- **FDS-OPC-17.21** While the device state is Misconfigured, the service shall load the configuration and the credential again after each reconnect period.
- **FDS-OPC-17.22** When a stop command is received, the service shall enter device state Stopped, whatever its current device state.
- **FDS-OPC-17.23** If loading the configuration fails while the service has no loaded configuration, then the service shall enter device state Faulted.
- **FDS-OPC-17.24** When the connection to the server is lost, the service shall enter device state Connecting.
- **FDS-OPC-17.25** If a connection attempt fails, then the service shall stay in device state Connecting until the next attempt, except in the cases of FDS-OPC-09.4, 09.6, and 09.7.
- **FDS-OPC-17.26** If the service closes the session because of server silence (FDS-OPC-23.7), then the service shall enter device state Connecting.

### FDS-OPC-18 Device state reporting · from URS-SYS-05, URS-DAQ-09, URS-DAQ-11

- **FDS-OPC-18.1** When the device state changes, the service shall log the previous and the new device state.
- **FDS-OPC-18.2** While the service is connected to the message broker, when the device state changes, the service shall publish a device state message within 1 s.
- **FDS-OPC-18.3** While the service is running and connected to the message broker, the service shall publish a device state message at least every 1 s.
- **FDS-OPC-18.4** From a failed reload (FDS-OPC-05.9) until the next successful load, the service shall mark each device state message as configuration outdated.

### FDS-OPC-26 System alarms · from URS-ALM-03, URS-ALM-09, URS-DAQ-09, URS-DAQ-11, URS-EVT-01

- **FDS-OPC-26.1** When the device enters device state Misconfigured, the service shall write an active alarm change record with cause configuration error into the Alarm store.
- **FDS-OPC-26.2** When the device enters device state Misconfigured, the service shall write an event record of kind system with cause configuration error into the Event store.
- **FDS-OPC-26.3** When the device leaves device state Misconfigured, the service shall write an inactive alarm change record with cause configuration error into the Alarm store.
- **FDS-OPC-26.4** When the device leaves device state Misconfigured, the service shall write a matching event record of kind system into the Event store.
- **FDS-OPC-26.5** When the service starts to mark device state messages as configuration outdated (FDS-OPC-18.4), the service shall write an active alarm change record with cause configuration change not applied into the Alarm store.
- **FDS-OPC-26.6** When the service starts to mark device state messages as configuration outdated, the service shall write an event record of kind system with that cause into the Event store.
- **FDS-OPC-26.7** When the next successful load ends the marking as configuration outdated, the service shall write an inactive alarm change record with cause configuration change not applied into the Alarm store.
- **FDS-OPC-26.8** When the next successful load ends the marking as configuration outdated, the service shall write a matching event record of kind system into the Event store.
- **FDS-OPC-26.9** The service shall write each System alarm change record and its event record through the Alarm queue and the Event queue, as FDS-CMP-06.9 to 06.13 and FDS-CMP-05.15 to 05.19 state.
- **FDS-OPC-26.10** The service shall write severity 700 and a message text naming the cause and the device into each System alarm change record and its event record.
- **FDS-OPC-26.11** When the service starts, the service shall write the current state of each System alarm of the device as a new alarm change record with the start time.
- **FDS-OPC-26.12** The service shall mark each event record of a System alarm as an alarm change.

### FDS-OPC-19 Error handling · from URS-SYS-10

- **FDS-OPC-19.1** If loading the configuration fails, then the service shall retry loading it after the reconnect period of the last loaded configuration, or 5000 ms if none was loaded.
- **FDS-OPC-19.2** If the settings are invalid, then the service shall retry loading the configuration after the reconnect period.
- **FDS-OPC-19.3** If loading or validating the configuration fails, then the service process shall keep running.
- **FDS-OPC-19.4** If closing the session fails, then the service shall log the error.
- **FDS-OPC-19.5** If closing the session fails during shutdown, then the service shall complete its shutdown with exit code 0.
- **FDS-OPC-19.7** If ManagementService has not answered a configuration request within 5000 ms, then the service shall treat the load as failed.
- **FDS-OPC-19.6** If processing or publishing one value fails, then the service shall continue processing and publishing the other values of the same and later notifications.

### FDS-OPC-20 Logging and health · from URS-SYS-10, URS-DAQ-10

- **FDS-OPC-20.1** The service shall write a structured log entry for every connection event.
- **FDS-OPC-20.9** If a connection attempt fails, then the service shall log an entry naming the device, the server status code, and the message the server returned.
- **FDS-OPC-20.10** If a connection attempt fails because no server answered, then the service shall log the network error message.
- **FDS-OPC-20.2** The service shall write a structured log entry for every error, except dropped values during a broker outage (FDS-OPC-20.8).
- **FDS-OPC-20.3** The service shall log messages of the OPC UA communication stack only at severity Warning or higher.
- **FDS-OPC-20.4** The service shall report ready on the health check endpoint only while the device state is Connected.
- **FDS-OPC-20.5** The service shall report live on the health check endpoint in every device state.
- **FDS-OPC-20.6** The production configuration shipped with the service shall define a container health check on the liveness endpoint only.
- **FDS-OPC-20.7** The service shall name the device in every log entry it writes.
- **FDS-OPC-20.8** While the message broker is unavailable, the service shall write one log entry at severity Error per broker outage, not one per dropped value.
- **FDS-OPC-20.11** If the service cannot load the definition of a structure data type from the server, then it shall log an entry naming the device and the data type.

### FDS-OPC-21 Metrics · from URS-DAQ-08

- **FDS-OPC-21.1** The service shall export the device state as an OpenTelemetry metric.
- **FDS-OPC-21.2** The service shall export the number of published values as an OpenTelemetry counter, from which the metrics backend computes the rate per second.
- **FDS-OPC-21.3** The service shall export the publish latency as an OpenTelemetry metric.
- **FDS-OPC-21.4** The service shall export the error count as an OpenTelemetry metric.
- ~~**FDS-OPC-21.5**~~ Removed in 0.10.0 — only summary figures are needed (DAQ Q-02, Q-36).
- ~~**FDS-OPC-21.6**~~ Removed in 0.10.0 — only summary figures are needed (DAQ Q-02, Q-36).

### FDS-OPC-22 Deployment and performance · from URS-SYS-09, URS-SYS-23

- **FDS-OPC-22.1** Each service instance shall serve exactly one device.
- **FDS-OPC-22.2** The service shall run as a container image.
- ~~**FDS-OPC-22.3** On the reference host, the service shall publish every value change of 10,000 active tags changing once per second at deadband 0 and publishing interval 1000 ms. (see Q-24)~~ Removed in 0.9.0 — replaced by FDS-OPC-22.8, load reduced to 1,000 active tags.
- **FDS-OPC-22.4** The service shall publish every value-changed message within 100 ms after receiving the server notification.
- **FDS-OPC-22.5** Where the device has a sub-500 ms configuration, the service shall get each value-changed message accepted by the message broker within 1.2 s after its source timestamp. (see Q-33, Q-34, Q-35)
- **FDS-OPC-22.6** On the reference host, 50 service instances with 200 active tags each, changing once per second, shall meet FDS-OPC-22.4.
- **FDS-OPC-22.7** If the publishing interval or the scan rate of an active tag is > 500 ms, then the service shall log a warning naming the device or the tag. (see Q-32)
- **FDS-OPC-22.8** On the reference host, the service shall publish every value change of 1,000 active tags changing once per second at deadband 0 and publishing interval 1000 ms, with FDS-OPC-22.4 holding.
- **FDS-OPC-22.9** The service shall support at most 1,000 active tags per device. (see Q-49)
- **FDS-OPC-22.10** On the reference host, while 200 active tags change once per second, each service instance shall use ≤ 1 % average CPU of the reference host.
- **FDS-OPC-22.11** On the reference host, while 200 active tags change once per second, each service instance shall use ≤ 128 MB memory.

### FDS-OPC-23 Bad quality on loss and stop · from URS-SYS-05, URS-SYS-16

- ~~**FDS-OPC-23.1** When the device enters device state Faulted, Reconnecting, or Stopped, the service shall publish every active tag with Bad quality within 1 s.~~ Removed in 0.6.0 — replaced by FDS-OPC-23.6.
- **FDS-OPC-23.2** When a stop command is received, the service shall publish every active tag with Bad quality before closing the session.
- **FDS-OPC-23.3** When the service shuts down, the service shall publish every active tag with Bad quality before closing the session.
- ~~**FDS-OPC-23.4** The service shall request a keep-alive interval of ≤ 1000 ms from the server.~~ Removed in 0.12.0 — cannot hold above 1000 ms publishing interval, replaced by FDS-OPC-23.9.
- **FDS-OPC-23.9** The service shall request a keep-alive interval of ≤ 1000 ms, or of one publishing interval where the publishing interval is above 1000 ms.
- ~~**FDS-OPC-23.5** If no notification or keep-alive message has been received from the server for 2000 ms, then the service shall treat the connection to the server as lost.~~ Removed in 0.11.0 — replaced by FDS-OPC-23.7, silence limit is a setting.
- ~~**FDS-OPC-23.6** When the device enters device state Faulted, Reconnecting, Stopped, or Misconfigured, the service shall publish every active tag with Bad quality within 1 s. (see Q-43)~~ Removed in 0.18.0 — owner decision 2026-12-16, state Reconnecting is dropped, replaced by FDS-OPC-23.11.
- **FDS-OPC-23.7** If no notification or keep-alive message has been received from the server for the silence limit, then the service shall treat the connection to the server as lost. (see Q-14)
- ~~**FDS-OPC-23.8** If the server revises the keep-alive interval above 1000 ms, then the service shall log a warning with the revised value.~~ Removed in 0.13.0 — replaced by FDS-OPC-23.10, which compares with the requested interval.
- **FDS-OPC-23.10** If the server revises the keep-alive interval above the interval requested in FDS-OPC-23.9, then the service shall log a warning with the revised value.
- **FDS-OPC-23.11** When the device enters device state Faulted, Stopped, or Misconfigured, or enters Connecting from Connected, the service shall publish every active tag with Bad quality within 1 s. (see Q-43)

### FDS-OPC-24 Insecure setting warnings · from URS-SEC-07

- **FDS-OPC-24.1** While auto-accept is on, when a connection attempt starts, the service shall log a warning naming the device and stating that auto-accept is on. (see Q-10, Q-39)
- **FDS-OPC-24.2** While the security mode is None, when a connection attempt starts, the service shall log a warning naming the device and stating that security mode None is set. (see Q-10, Q-39)

### FDS-OPC-25 UserName without protection, accepted security risk (owner decision 2026-12-10) · from URS-SEC-07

- **FDS-OPC-25.1** While the authentication mode is UserName and the security mode is None, when a connection attempt starts, the service shall log a warning naming the device. (see Q-12, Q-39)
- **FDS-OPC-25.2** The warning of FDS-OPC-25.1 shall state that the user name and password may cross the network unencrypted. (see Q-12)
- **FDS-OPC-25.3** Where the authentication mode is UserName and the security mode is None, the service shall treat the settings as valid. (see Q-12)

## Out of scope

- Restarting the container automatically on a failed health check — owner decision 2026-12-17: the service ships for Docker Compose, which does not restart on a failed health check.
- Storing configuration — owned by ManagementService.
- The value rules of group 14 for fields of standard OPC UA structures — owner decision 2026-12-17: those fields follow the OPC UA JSON encoding, for example a localized text as text and locale.
- Live tag values, history, and alarms — owned by TagService, HistorianService, and AlarmService.
- OPC UA server functionality — the service is a client only.
- Events and alarms from the server — out of scope for devices without the EUROMAP 77 interface profile, specified in [euromap77.fds.md](euromap77.fds.md) for EUROMAP 77 devices.
- Browsing the server address space — out of scope for devices without the EUROMAP 77 interface profile, specified in [euromap77.fds.md](euromap77.fds.md) for EUROMAP 77 devices.
- Development environment and test plan — not functional behavior.
- Server redundancy and failover — each device points to one server endpoint.
- Trust-list management (moving certificates between the rejected and the trusted list) — an operator task outside the service.
- Method calls on the server — out of scope for devices without the EUROMAP 77 interface profile, specified in [euromap77.fds.md](euromap77.fds.md) for EUROMAP 77 devices.
- Changing the value queue size per site — owner decision 2026-12-17: the size is fixed (FDS-OPC-15.13).
- Writing arrays and structures — not in this version, owner decision 2026-12-16 (Q-51).
- Historical access to server data — history is owned by HistorianService.
- Keeping value changes that occur while the message broker is unavailable — owner decision 2026-12-10: during an outage the device is down too, so only the current values are published afterwards (FDS-OPC-15.8). Discarding from a full value queue while the broker is available but slow (FDS-OPC-15.9) is not outage buffering (see Q-47).
- Setting the tags of a device service that is down (crashed, host lost, or network lost) to Bad quality — done by the device service monitoring outside this service.
- Detecting a silent service, and the limit for it — belong to the watching component, which uses the device state message (FDS-OPC-18.3) as heartbeat with a configurable limit, default 3 s.
- Keeping the audit trail record of a write — the service does not know the user, so the requester's side records it.
- Encryption of credentials at rest — a duty of the secret store, the service never persists credentials (FDS-OPC-04.4).
- Starting without ManagementService from a local copy of the last configuration — not in this version, the service needs ManagementService to start (FDS-OPC-01.6).
- Displaying log entries and metrics — done by other parts of the system from the log entries and the metrics.
- ~~Raising alarms from the device state message~~ Replaced by group 26 (owner decision 2026-12-23, the service writes System alarms).
- Publishing device state changes that occur while the message broker is unavailable — owner decision 2026-12-16: the broker is critical, no state changes are expected while it is down, and they are not published afterwards (FDS-OPC-18.2, 18.3).
- Informing users that the message broker is unavailable — later work, owner decision 2026-12-16.
- Recovering the current device state after a broker outage by pulling it from the devices — later work, owner decision 2026-12-16.
- A limit on the number of connection attempts — owner decision 2026-12-16: the service retries forever.
- ~~Publishing values of standard structure types without a server-provided structure definition as JSON objects~~ Removed in 0.24.0 — owner decision 2026-12-17, standard structure types are included (Term Structure).
- Publishing an enumeration inside a structure by its name — owner decision 2026-12-16: it publishes as its integer value.

## Open questions

- ~~**Q-01**~~ Resolved in 0.5.0: DAQ and SEC URS written, groups name their parents.
- ~~**Q-02**~~ Resolved in 0.5.0: scaling stays in this service, edge cases give Bad quality (FDS-OPC-14.3 … 14.6).
- ~~**Q-03**~~ Resolved in 0.9.0: ManagementService is the only source in production, local configuration in development only (FDS-OPC-01.6, 01.7).
- ~~**Q-04**~~ Resolved in 0.6.0: non-OPC UA type gives Misconfigured, no connection (FDS-OPC-17.9, 17.12).
- ~~**Q-05**~~ Resolved in 0.9.0: one Error-level log entry per validation error, device state Misconfigured (FDS-OPC-02.5, 17.8). Whether this satisfies "show" is asked in Q-39.
- ~~**Q-06**~~ Resolved in 0.9.0: change takes effect within 1 reconnect period, device changes may reconnect the session, tag-only changes do not (FDS-OPC-05.1, 05.2).
- ~~**Q-07**~~ Resolved in 0.9.0: new attempt within 1 reconnect period after reconnection stopped (FDS-OPC-06.6).
- ~~**Q-08**~~ Resolved in 0.9.0: error names device and missing item, never the secret, state Misconfigured, retry after 1 reconnect period, missing password is incomplete for UserName (FDS-OPC-04.5 … 04.8, 17.10).
- ~~**Q-09**~~ Resolved in 0.9.0: encryption at rest is a duty of the secret store, the service never persists credentials (FDS-OPC-04.4, Out of scope).
- ~~**Q-10**~~ Resolved in 0.5.0: no enforcement, warning at every connection attempt (FDS-OPC-24.1, 24.2).
- **Q-11** @ivu — Which security policy is used for the configured security mode? Default: the most secure policy the server offers for that mode.
- ~~**Q-12**~~ Resolved in 0.5.0: UserName with security mode None allowed, with warning (FDS-OPC-25).
- ~~**Q-13**~~ Resolved in 0.9.0: queue size and overflow policy are per device, server default when unset (FDS-OPC-10.8 … 10.11).
- ~~**Q-14**~~ Resolved in 0.5.0: 3 s budget confirmed, Bad values carry last server contact (FDS-OPC-12.7).
- ~~**Q-15**~~ Resolved in 0.9.0: every value change is published at deadband 0 or unset, and for non-numeric values (FDS-OPC-13.5, 13.6).
- ~~**Q-16**~~ Resolved in 0.9.0: arrays and structures give Bad quality, localized text becomes its text, date-time becomes UTC, structure support deferred (FDS-OPC-14.11 … 14.14, Out of scope).
- ~~**Q-17**~~ Resolved in 0.9.0: tolerate broker acknowledgements delayed by up to 10 s (FDS-OPC-15.4).
- ~~**Q-18**~~ Resolved in 0.4.0: no outage buffering, current values published on return (FDS-OPC-15.8).
- ~~**Q-19**~~ Resolved in 0.9.0: reply deadline 5000 ms, writes to Input tags rejected, concurrent writes in arrival order, sent write without result gives outcome unknown (FDS-OPC-16.9, 16.13, 16.15, 16.18). Unsent write asked in Q-40.
- ~~**Q-20**~~ Resolved in 0.9.0: device state message on the message broker within 1 s (FDS-OPC-18.2).
- ~~**Q-21**~~ Resolved in 0.9.0: shutdown completes with exit code 0 when closing the session fails (FDS-OPC-19.5).
- ~~**Q-22**~~ Resolved in 0.9.0: liveness while the process responds, readiness while Connected (FDS-OPC-20.4, 20.5).
- ~~**Q-23**~~ Resolved in 0.9.0: one span per published batch and one per write request (FDS-OPC-21.5, 21.6). Need asked in Q-36.
- ~~**Q-24**~~ Resolved in 0.9.0: reference host 4 vCPU and 8 GB RAM, load reduced to 1,000 active tags, ≤ 1 % CPU and ≤ 128 MB per instance with 200 active tags, at most 1,000 active tags per device (FDS-OPC-22.8 … 22.11).
- **Q-25** @ivu — `docs/requirements/README.md` now exists, but the area code `OPC` is not registered in it. Default: register `OPC` for the OPC UA device service. Not blocking for now, but the owner should consider [BLOCKING] because all IDs depend on the area code.
- ~~**Q-26**~~ Resolved in 0.6.0: start command never overrides a disabled device (FDS-OPC-05.6 … 05.8).
- ~~**Q-27**~~ Resolved in 0.9.0: an invalid tag makes only that tag invalid, published with Bad quality (FDS-OPC-02.9 … 02.11).
- **Q-28** @ivu — What is the application certificate lifetime, and when is it renewed? Default: 12 months, renewal 7 days before expiry (FDS-OPC-07.7), and a warning every 24 h from 30 days before expiry (FDS-OPC-07.8), so that the new certificate can be trusted on the server in time. FDS-OPC-07.8 has no URS need behind it until SEC Q-04 is decided.
- **Q-29** @ivu — Does auto-accept override a host name mismatch, an expired or not-yet-valid server certificate, or a revoked server certificate? Default: it does not, and auto-accept only overrides a missing trusted-list entry.
- **Q-30** @ivu — Does the deadband apply to the raw or to the scaled value? Default: the raw value.
- **Q-31** @ivu — Are tags with write-only data access excluded from monitoring? Default: excluded, and the term Active tag is narrowed accordingly.
- **Q-32** @ivu — Is a publishing interval or scan rate > 500 ms, which can break URS-SYS-09, rejected as invalid or only logged? Default: only logged as a warning (FDS-OPC-22.7).
- **Q-33** @ivu — Does a configured deadband relax URS-SYS-09 for the value changes it filters out? Default: yes, a deadband is a deliberate engineering choice.
- **Q-34** @ivu — Does the OPC UA server count as "the device" for URS-SYS-09, so that the polling delay of a gateway behind it is outside the product? Default: yes, and FDS-OPC-22.5 counts from the server source timestamp.
- **Q-35** @ivu — Request age (FDS-OPC-16.10) and freshness (FDS-OPC-22.5) compare clocks of different hosts. Which clock synchronization is assumed? Default: the requester, the service, and the server are synchronized to within 100 ms.
- ~~**Q-36**~~ Resolved in 0.10.0: trace spans dropped, timings only as summary metrics (FDS-OPC-21.3), per DAQ Q-02.
- ~~**Q-37**~~ Resolved in 0.11.0: the device state message is the heartbeat, detection belongs to the watching component, default 3 s (Out of scope, FDS-OPC-18.3).
- ~~**Q-38**~~ Resolved in 0.11.0: keep-alive ≤ 1000 ms stays, silence limit is a per-device setting with default 2000 ms, warning on a revised interval (FDS-OPC-02.12, 03.8, 23.7, 23.8).
- ~~**Q-39**~~ Resolved in 0.10.0: the log entry and the Misconfigured device state are this service's part. The service writes the System alarm from that state (URS-DAQ-09, group 26 since 0.27.0), and the Process engineer opens the device's log entries (URS-DAQ-10, FDS-OPC-20.7).
- **Q-40** @ivu — Which reply does the requester get for a write request that has not been sent to the server by the reply deadline? Default: a rejection with reason timeout (FDS-OPC-16.16), because the value was certainly not written.
- ~~**Q-41**~~ Resolved in 0.11.0: rounding half away from zero also applies to write values (FDS-OPC-16.20).
- ~~**Q-42**~~ Resolved in 0.12.0: disabled device gives Stopped (FDS-OPC-17.20), configuration and credential are loaded again after each reconnect period (FDS-OPC-17.21).
- **Q-43** @ivu — Which tags does FDS-OPC-23.11 publish with Bad quality when the device enters Misconfigured and no tag list can be parsed? Default: the active tags of the last valid configuration, and none if no valid configuration was loaded since process start.
- **Q-44** @ivu — Carried over from Q-26: does the service connect automatically on process start or only after a start command, and how long does a stop command keep the device stopped? Default: it connects on process start if the device is enabled, and a stop command keeps it stopped until the next start command or process start.
- **Q-45** @ivu — After an overflow episode, does the service publish the current value of every active tag, regardless of change filtering, so that consumers do not keep a value whose change was discarded? Default: yes, as in FDS-OPC-15.8, and a matching line is added to group 15.
- ~~**Q-46**~~ Resolved in 0.8.0: episode ends when the value queue is at most 50 % full.
- **Q-47** @ivu — The value queue serves broker slowness, not outage buffering, which Q-18 ruled out. What happens to the value queue when the message broker becomes unavailable? Default: the service empties it without publishing its values and queues no values until the broker is available again, then FDS-OPC-15.8 applies. Discarding at outage start counts as no overflow episode.
- ~~**Q-48**~~ Resolved in 0.22.0: the value queue holds 100,000 values, fixed (FDS-OPC-15.13).
- **Q-49** @ivu — What does the service do when a device has more than 1,000 active tags (FDS-OPC-22.9)? Default: it monitors all of them and logs a warning naming the device and the count.
- ~~**Q-50**~~ Resolved in 0.20.0: new tag data type Json [PROPOSED] (FDS-OPC-14.22).
- ~~**Q-51**~~ Resolved in 0.20.0: read only in this version (Out of scope).
- ~~**Q-52**~~ Resolved in 0.20.0: not scaled (FDS-OPC-14.23), change filtering compares the whole value (FDS-OPC-13.5).
- ~~**Q-53**~~ Resolved in 0.28.0: severity 700 for both causes, message text naming the cause and the device (FDS-OPC-26.10, owner decision 2026-12-23).
- ~~**Q-54**~~ Resolved in 0.28.0: at start the current state is written again as a new record with the start time (FDS-OPC-26.11, owner decision 2026-12-23).

## Changelog

- 0.1.0 2026-12-07 @ivu — Initial free-form draft (old IDs OPC-CFG-01 … OPC-NFR-04, with implementation status marks).
- 0.2.0 2026-12-09 @ivu — Converted to kit format: one-line EARS requirements under groups FDS-OPC-01 … 22, design and implementation-status content removed for a future SDS, ambiguities moved to Open questions.
- 0.3.0 2026-12-09 @ivu — Applied spec review: fixed contradictions in 05.1, 08.1, 08.4, 13.1, 17.5, 19.1, added failure lines in groups 02, 07, 08, 09, 16, added Terms, Out-of-scope items, and Q-26 … Q-31. 0.1.0 IDs retired.
- 0.4.0 2026-12-10 @ivu — Traced to `system.urs.md`: no outage buffering (15.5 … 15.7 struck, Q-18 resolved), added lines for URS-SYS-05, 08, 09, 18, 23 (07.8, 15.8, 16.10 … 16.13, 18.3, 20.6, 22.5 … 22.7, group 23), added Q-32 … Q-38.
- 0.5.0 2026-12-10 @ivu — Resolved Q-01, Q-02, Q-10, Q-12, Q-14: added 12.7, 14.4 … 14.6, groups 24 and 25, the term Last server contact, and Q-39.
- 0.6.0 2026-12-10 @ivu — Added device state Misconfigured (17.8 … 17.13, 23.6), start never overrides disabled (05.6 … 05.8), 14.7, 14.8, 16.14 … 16.19, terms Reply deadline and Outcome unknown. Struck 03.6, 03.7. Resolved Q-04, Q-26. Added Q-40 … Q-44.
- 0.7.0 2026-12-10 @ivu — Non-finite value gives Bad quality and no value (14.9), value queue discards oldest with one Warning per overflow episode (15.9 … 15.12). Added terms Non-finite value, Value queue, Overflow episode, and Q-45 … Q-48.
- 0.8.0 2026-12-10 @ivu — Resolved Q-46 (episode ends at value queue ≤ 50 % full), added 14.10, shortened 22.5 with the term Sub-500 ms configuration, slimmed struck lines, resolved questions, and Changelog.
- 0.9.0 2026-12-10 @ivu — Resolved Q-03, 05 … 09, 13, 15 … 17, 19 … 24, 27: added 01.6, 01.7, 02.11, 04.6 … 04.8, 10.8 … 10.11, 13.6, 14.11 … 14.14, 22.8 … 22.11, struck 10.5, 10.6, 22.3, two Out-of-scope items, Q-49.
- 0.10.0 2026-12-14 @ivu — Spans dropped (21.5, 21.6 struck), Q-36 and Q-39 resolved.
- 0.11.0 2026-12-14 @ivu — Owner batch: device state on session close (17.7, 17.13 struck, 17.14 … 17.19), silence limit setting (02.12, 03.8, 23.5 struck, 23.7, 23.8), 11.6, 11.7, 14.15, 16.20, 20.8, 21.2 reworded, one Out-of-scope item, Q-37, 38, 41 resolved, Q-42 narrowed.
- 0.12.0 2026-12-14 @ivu — Q-42 resolved (17.20, 17.21), SDS Q-04 answered (02.13, 23.4 struck, 23.9).
- 0.13.0 2026-12-14 @ivu — Owner decisions on tester findings: a stop command gives Stopped in every state (17.22), keep-alive warning compares with the requested interval (23.8 struck, 23.10).
- 0.14.0 2026-12-14 @ivu — Owner decisions: a failed reload keeps the running device (05.9, 05.10), Faulted on load failure only without a loaded configuration (17.11 struck, 17.23), one Out-of-scope item (no start without ManagementService). 05.1 and 05.2 name the reload-failure exception.
- 0.15.0 2026-12-14 @ivu — Owner decisions: device state message marks an outdated configuration (18.4, from URS-DAQ-11), configuration requests time out after 5000 ms (19.7).
- 0.16.0 2026-12-16 @ivu — Owner decision of 2026-12-16 after an integration test finding (empty localized text arrived as null): empty or missing localized text is published as an empty string (14.16).
- 0.17.0 2026-12-16 @ivu — Owner decision of 2026-12-16 on SDS Q-32: 18.2 and 18.3 apply only while connected to the message broker, state changes during an outage are not published later, two Out-of-scope items (user information, state recovery).
- 0.18.0 2026-12-16 @ivu — Owner decisions of 2026-12-16: the service retries forever (06.6, 17.6, 17.17 struck, 06.4 and 06.5 reworded), state Reconnecting dropped (17.4, 17.5, 17.16, 23.6 struck, added 17.24 … 17.26, 23.11), connection failures logged with the server response (20.9, 20.10), one Out-of-scope item.
- 0.20.0 2026-12-16 @ivu — Owner accepted the defaults of Q-50 … Q-52: Json tag data type (14.22), no scaling of arrays and structures (14.23), writing them out of scope.
- 0.21.0 2026-12-16 @ivu — Owner decisions of 2026-12-16: failure to load a structure type definition is logged (20.11), two Out-of-scope items (standard structure types without a structure definition publish Bad, enumerations in structures publish as integers).
- 0.23.0 2026-12-17 @ivu — Owner decision: the service ships for Docker Compose (SDS Q-18), 20.6 reworded to a health check on the liveness endpoint only, automatic restart on a failed health check out of scope.
- 0.24.0 2026-12-17 @ivu — Owner decisions: Structure term covers standard and server-defined types (14.18, 14.21), Out-of-scope item on standard structure types struck, one Warning per tag on a structure that cannot convert to JSON (14.24).
- 0.25.0 2026-12-17 @ivu — Owner decision on SDS Q-44: the Warning of 14.24 is logged once per tag per service run, and the strike of the Out-of-scope item on standard structure types is confirmed.
- 0.26.0 2026-12-17 @ivu — Owner accepted the risks of the OPC UA JSON encoding for standard structures (one Out-of-scope item).
- 0.22.0 2026-12-17 @ivu — Owner decisions of 2026-12-17: value queue fixed at 100,000 values (15.13, Q-48 resolved, one Out-of-scope item), write requests received again within 30 s after broker connection restored (16.21, owner 2026-12-17).
- 0.19.0 2026-12-16 @ivu — Owner decisions of 2026-12-16: arrays and structures published as JSON for every device (14.11, 14.12 struck, 14.17 … 14.21 added), deferred-conversion Out-of-scope item deleted, events, browsing, and method calls moved to euromap77.fds.md for EUROMAP 77 devices, Q-50 … Q-52.
- 0.27.0 2026-12-23 @ivu — Owner decisions 2026-12-23 (ADR-0004 section 4): System alarms written into the Alarm and Event stores (group 26), Out-of-scope item on raising alarms replaced, Q-39 pointed to group 26, Q-53 and Q-54.
- 0.28.0 2026-12-23 @ivu — Owner decisions 2026-12-23 (ADR-0005): System alarm event records marked as alarm change (26.12), Q-53 and Q-54 resolved.
- 0.10.0 2026-12-14 @ivu — Traced to URS 0.2.0: added URS-DAQ-09 and URS-DAQ-10 as parents (groups 17, 18, 20), added 20.7, struck 21.5, 21.6, renamed group 21 to Metrics, resolved Q-36, Q-39, added one Out-of-scope item.
