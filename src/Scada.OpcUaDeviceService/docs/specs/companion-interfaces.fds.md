---
title: Companion interfaces
level: FDS
area: CMP
project: Scada.OpcUaDeviceService
parents: [URS-DAQ-01, URS-DAQ-02, URS-DAQ-12, URS-DAQ-17, URS-EVT-01, URS-EVT-02, URS-EVT-03, URS-ALM-01, URS-ALM-02, URS-ALM-04, URS-SYS-05, URS-SYS-06, URS-SYS-09, URS-SYS-15, URS-SYS-18, URS-SEC-03]
status: Draft
owner: "@ivu"
version: 0.18.0
last_updated: 2026-12-26
---

# Companion interfaces — Functional Design

This FDS lists the OPC UA client capabilities the service needs to connect a device that offers a companion interface, built on OPC UA DI and EUROMAP 83. It extends [opc-ua-device.fds.md](opc-ua-device.fds.md) and does not repeat its lines. The names a companion specification defines are in one profile FDS per specification, today [euromap77.fds.md](euromap77.fds.md). The requirements are delivered in four phases, tagged on each group heading. Phase 4 holds the facets. File transfer and the watchdog are on hold, tagged [on hold].

## Terms

Terms of [opc-ua-device.fds.md](opc-ua-device.fds.md) apply (Service, Device, Server, Tag address, Active tag, Quality, Value-changed message, Write request, Reply deadline, Security mode, Authentication mode, Credential).

- **Companion profile:** the set of names a companion specification defines: interface type, identification object, namespace URIs, containers, facets, event types, methods, profile files, and watchdog methods. The Interface profile of a device selects it. The text calls it "the profile".
- **Interface:** an instance of the interface type of the profile, found under the DeviceSet object of the server.
- **Container:** an object of an Interface that the profile names as a holder of Placeholder instances.
- **Placeholder instance:** an object in a Container, or below another Placeholder instance, which is present only where the device has that part.
- **Facet:** a part of the profile, either mandatory or optional. The server lists its facets in ServerProfileArray of its ServerCapabilities.
- **Structure value:** a value of a custom structured data type defined by the server.
- **Enumeration value:** a value of an enumerated data type, with an integer and a name.
- **Event:** an OPC UA event received through a subscription on an Interface.
- **Condition:** an OPC UA alarm condition received as an event.
- **Method call:** a call of an OPC UA method of the server with input arguments, returning output arguments and a status code.
- **File transfer:** the temporary transfer of a profile file between the service and the server.
- **Profile file:** a file that the profile names for File transfer.
- **Watchdog:** a timer of an Interface that the server runs and that the service resets by a watchdog method of the profile.
- **Namespace URI addressing** [PROPOSED]**:** a tag address that names a namespace by its URI instead of by its session-specific index.
- **Browse path** [PROPOSED]**:** a tag address made of browse names, starting at an Interface.
- **Method call request** [PROPOSED]**:** a request-response message asking the service to make a method call.
- **Variable list:** the variables of a Companion profile, per component type, that the product offers for tag creation.
- **Reconnect on failed discovery:** the device setting that says whether a failed first discovery of a session ends the session so that the next connection attempt repeats the discovery.
- **Discovery result message** [PROPOSED]**:** a message from the service to ManagementService listing what discovery found on an Interface. Its fields are the same for every profile.
- **Event store:** the database of the EventService in which device services keep event records, see [event-history.fds.md](../../../Scada.EventService/docs/specs/event-history.fds.md).
- **Event record:** the stored copy of one event, as in [events.urs.md](../../../../docs/requirements/events.urs.md).
- **Event queue:** the bounded queue of event records of one device that wait to be written into the Event store.
- **Alarm store:** the database of the AlarmService in which device services keep alarm change records.
- **Alarm change record:** the stored copy of one alarm change, as in [alarms.urs.md](../../../../docs/requirements/alarms.urs.md).
- **Alarm queue:** the bounded queue of alarm change records of one device that wait to be written into the Alarm store.
- **Active state of a Condition:** whether the alarm of the Condition is active after a change, read from the ActiveState of an alarm Condition, and for a Condition without an ActiveState, Retain true means active.
- **Event-type-specific field:** a field that an event type adds beyond the fields every event has.
- **Security policy** [PROPOSED]**:** the device setting that selects the OPC UA security policy of the secure channel.
- **Interface profile** [PROPOSED]**:** the device setting that selects the Companion profile of the device.
- **File transfer option** [PROPOSED]**:** the device setting that enables File transfer for the device.

## Requirements

### FDS-CMP-01 Namespace URI addressing [phase 1] · from URS-DAQ-02

- **FDS-CMP-01.1** Where a tag address uses namespace URI addressing, the service shall accept the namespace URI in place of a namespace index.
- **FDS-CMP-01.2** When a session is established, the service shall resolve each namespace URI of the active tags to the namespace index of that session.
- **FDS-CMP-01.3** If a namespace URI is not in the namespace table of the server, then the service shall publish that tag with Bad quality, the detection time as timestamp, and no value.
- **FDS-CMP-01.4** If a namespace URI is not in the namespace table of the server, then the service shall log an entry at severity Error identifying the tag.
- **FDS-CMP-01.5** If a namespace URI is not in the namespace table of the server, then the service shall keep acquiring all other active tags.

### FDS-CMP-02 Browse path addressing [phase 1] · from URS-DAQ-02

- **FDS-CMP-02.1** Where a tag address is a browse path, the service shall resolve it to a node relative to the Interface named in the address.
- **FDS-CMP-02.2** When a session is established, the service shall resolve the browse path of each active tag again.
- **FDS-CMP-02.3** If a browse path does not lead to exactly one node, then the service shall publish that tag with Bad quality, the detection time as timestamp, and no value.
- **FDS-CMP-02.4** If a browse path does not lead to exactly one node, then the service shall log an entry at severity Error identifying the tag.
- **FDS-CMP-02.5** If a browse path does not lead to exactly one node, then the service shall keep acquiring all other active tags.
- **FDS-CMP-02.6** The service shall accept a browse path in the Tag address in the syntax `imm=<interface name>/<namespace URI>#<BrowseName>/…`, with one `/` between elements, for every profile.
- **FDS-CMP-02.7** Where an element of a browse path is a plain name, the service shall use the namespace of the previous element for that name.
- **FDS-CMP-02.8** If resolving the browse path of one tag fails while the service adds its tags, then the service shall treat only that tag as a tag error, without failing the connection attempt.

### FDS-CMP-03 Discovery [phase 1] · from URS-DAQ-12, URS-DAQ-17

- **FDS-CMP-03.1** When a session is established, the service shall find every Interface under the DeviceSet object of the server.
- **FDS-CMP-03.2** The service shall treat an instance of a subtype of the interface type of the profile as an Interface.
- **FDS-CMP-03.3** For each Interface found, the service shall read the identification object of the profile.
- **FDS-CMP-03.4** When listing Placeholder instances, the service shall treat a Placeholder instance whose IsPresent value is false as not present.
- **FDS-CMP-03.5** When a session is established, the service shall read the facets of the server from ServerProfileArray.
- **FDS-CMP-03.6** When the server announces a model change for a Container of an Interface, the service shall repeat the discovery of that Interface.
- **FDS-CMP-03.7** When the NodeVersion of a Container of an Interface changes, the service shall repeat the discovery of that Interface.
- **FDS-CMP-03.8** When discovery of the Interfaces completes, the service shall send a Discovery result message to ManagementService.
- **FDS-CMP-03.9** While the message broker is unavailable, the service shall drop each Discovery result message, as it does for tag values.
- **FDS-CMP-03.10** For each Interface found, the service shall list its present Placeholder instances in the Containers of the profile.
- **FDS-CMP-03.11** If the service cannot monitor the model changes or the NodeVersion of a Container, then the service shall log an entry at severity Error naming the device.
- **FDS-CMP-03.12** If the session ends while a discovery runs, then the service shall log the ended discovery at severity Information.
- **FDS-CMP-03.13** For each Interface and each component present, the service shall list the variables of the Variable list that the server provides.
- **FDS-CMP-03.14** The service shall send the data type of each listed variable in the Discovery result message.
- **FDS-CMP-03.15** If the objects below an Interface nest deeper than 10 levels, then the service shall log an entry at severity Error naming the device and fail that discovery.
- **FDS-CMP-03.16** If the data type of a variable cannot be read, then the service shall log an entry at severity Warning naming the variable and leave it out of the Variable list.
- ~~**FDS-CMP-03.17** If the first discovery of a session fails, then the service shall log an entry at severity Error and fail the connection attempt.~~ Replaced by FDS-CMP-03.18 to 03.21 (owner decision 2026-12-22, configurable reconnect).
- **FDS-CMP-03.18** The service shall provide the Reconnect on failed discovery device setting with the values on and off.
- **FDS-CMP-03.19** Where Reconnect on failed discovery is not set for a device, the service shall use the value on.
- **FDS-CMP-03.20** If the first discovery of a session fails while Reconnect on failed discovery is on, then the service shall log an entry at severity Error and fail the connection attempt.
- **FDS-CMP-03.21** If the first discovery of a session fails while Reconnect on failed discovery is off, then the service shall log an entry at severity Error and keep the session.
- **FDS-CMP-03.22** If the facets of the server cannot be read or are not valid, then the service shall log an entry at severity Error naming the device and fail that discovery.
- **FDS-CMP-03.23** When listing the variables of an Interface or a component, the service shall also list each of its properties whose BrowseName is in a namespace of the Variable list.
- **FDS-CMP-03.24** When listing the variables of an Interface or a component, the service shall also list each variable whose BrowseName is Message or Severity in the OPC UA base namespace.

### FDS-CMP-04 Value kinds [phase 1] · from URS-DAQ-02, URS-SYS-09

- **FDS-CMP-04.1** The service shall read an Enumeration value as its integer and its name.
- **FDS-CMP-04.2** The service shall deliver a bit-mask value of an OptionSet type as the JSON object `{ "value", "names" }`, with the integer and the names of the set bits.
- **FDS-CMP-04.3** The service shall deliver a multi-state discrete value as the JSON object `{ "value", "name" }`, with the name taken from its EnumValues property.
- **FDS-CMP-04.4** The service shall read a Duration value in milliseconds.
- **FDS-CMP-04.5** The service shall read an image value as a byte string.
- **FDS-CMP-04.6** For an analog item value, the service shall read its EngineeringUnits and EURange properties and deliver them in the Discovery result message only.
- **FDS-CMP-04.7** When a value is an Enumeration value, the service shall publish it as the JSON object `{ "value", "name" }`, with its integer and its name.
- **FDS-CMP-04.8** The service shall read the structure type definitions of the server, whether the server provides them as a DataTypeDefinition attribute or as a data type dictionary.

### FDS-CMP-05 Events [phase 2] · from URS-SYS-15, URS-DAQ-12, URS-EVT-01, URS-EVT-02

- **FDS-CMP-05.1** While the device is Connected, the service shall subscribe to events of each Interface found.
- **FDS-CMP-05.2** The service shall request events of the event types of the profile and their subtypes.
- ~~**FDS-CMP-05.3** The service shall send each event of an event type of the profile, or of a subtype, as an Event message.~~ Replaced by FDS-CMP-05.12 (owner decision 2026-12-22, ADR-0004 event store).
- ~~**FDS-CMP-05.4** The service shall include the event time, the severity, and the event type in each Event message.~~ Replaced by FDS-CMP-05.10 (owner decision 2026-12-21, content as in ADR 0002).
- ~~**FDS-CMP-05.10** The service shall include the event id, event type, event time, severity, message, and source name in each Event message, and the condition id for a Condition.~~ Replaced by FDS-CMP-05.13 (owner decision 2026-12-22, ADR-0004 event store).
- ~~**FDS-CMP-05.11** The service shall send the Event messages of a device in the order in which it receives the events.~~ Replaced by FDS-CMP-05.14 (owner decision 2026-12-22, ADR-0004 event store).
- **FDS-CMP-05.5** When a session is established, the service shall renew the event subscription of each Interface.
- ~~**FDS-CMP-05.6** If the server rejects the event subscription of an Interface, then the service shall log an entry at severity Error with the server status code.~~ Replaced by FDS-CMP-05.8 (owner decision 2026-12-21, log and throw).
- ~~**FDS-CMP-05.7** While the message broker is unavailable, the service shall drop each Event message, as it does for tag values.~~ Replaced by FDS-CMP-05.15 to 05.17 (owner decision 2026-12-22, ADR-0004 event store).
- ~~**FDS-CMP-05.8** If the server rejects the event subscription of an Interface, then the service shall log an entry at severity Error with the server status code and fail the connection attempt.~~ Replaced by FDS-CMP-05.24 (owner decision 2026-12-25, stay connected without events).
- **FDS-CMP-05.24** If the server rejects the event subscription of an Interface, then the service shall log an Error with the status code and keep the session without those events.
- **FDS-CMP-05.9** If the service cannot handle one received event, then the service shall log an entry at severity Error and drop that event.
- **FDS-CMP-05.12** The service shall write each event of an event type of the profile, or of a subtype, as an event record into the Event store.
- **FDS-CMP-05.13** The service shall write the device, event id, event type, event time, severity, message, and source name into each event record, and the condition id for a Condition.
- **FDS-CMP-05.14** The service shall write the event records of a device in the order in which it receives the events.
- **FDS-CMP-05.15** While the Event store cannot be written, the service shall keep the event records of a device in its Event queue and retry writing them.
- **FDS-CMP-05.16** If the Event queue of a device is full, then the service shall discard the oldest event record in it for each new one.
- **FDS-CMP-05.17** The service shall log the discarded event records of an overflow episode of the Event queue as FDS-OPC-15.10 to 15.12 state for values.
- **FDS-CMP-05.18** The service shall hold up to 10,000 event records in the Event queue of a device.
- **FDS-CMP-05.19** If writing event records into the Event store fails, then the service shall log an entry at severity Warning naming the device.
- **FDS-CMP-05.20** The service shall mark each event record that holds no Condition as no alarm change.
- **FDS-CMP-05.21** The service shall write the Event-type-specific fields of an event into its event record, with none for an event without such fields.
- **FDS-CMP-05.22** If an Event-type-specific field of an event cannot be converted, then the service shall write the event record without that field.
- **FDS-CMP-05.23** If an Event-type-specific field cannot be converted, then the service shall log an entry at severity Warning naming the device, the event type, and the field.


### FDS-CMP-06 Alarms and conditions [phase 2] · from URS-SYS-15, URS-DAQ-12, URS-EVT-03, URS-ALM-01, URS-ALM-02, URS-ALM-04

- **FDS-CMP-06.1** When a session is established, the service shall request a condition refresh so that it knows the active Conditions.
- ~~**FDS-CMP-06.2** The service shall send each Condition it receives as an Event message.~~ Replaced by FDS-CMP-06.6 (owner decision 2026-12-22, ADR-0004 event store).
- ~~**FDS-CMP-06.3** If the condition refresh fails, then the service shall log an entry at severity Error with the server status code and fail the connection attempt.~~ Replaced by FDS-CMP-06.4 and 06.5 (owner decision 2026-12-21, servers without condition refresh).
- **FDS-CMP-06.4** If the server reports that it does not support the condition refresh, then the service shall log an entry at severity Warning and continue without it.
- **FDS-CMP-06.5** If the condition refresh fails for any other reason, then the service shall log an entry at severity Error with the server status code and fail the connection attempt.
- **FDS-CMP-06.6** The service shall write each Condition it receives as an event record into the Event store.
- **FDS-CMP-06.7** The service shall write each Condition change it receives as an alarm change record into the Alarm store, the Condition being the alarm.
- **FDS-CMP-06.8** The service shall write the device, alarm, device time, severity, message text, and the active state of the Condition after the change into each alarm change record.
- **FDS-CMP-06.9** While the Alarm store cannot be written, the service shall keep the alarm change records of a device in its Alarm queue and retry writing them.
- **FDS-CMP-06.10** If the Alarm queue of a device is full, then the service shall discard the oldest alarm change record in it for each new one.
- **FDS-CMP-06.11** The service shall log the discarded alarm change records of an overflow episode of the Alarm queue as FDS-OPC-15.10 to 15.12 state for values.
- **FDS-CMP-06.12** The service shall hold up to 10,000 alarm change records in the Alarm queue of a device.
- **FDS-CMP-06.13** If writing alarm change records into the Alarm store fails, then the service shall log an entry at severity Warning naming the device.
- **FDS-CMP-06.14** The service shall write the event record and the alarm change record of one Condition change independently, so that one write can succeed while the other still retries.
- **FDS-CMP-06.15** The service shall mark the event record of each Condition change as an alarm change.
### FDS-CMP-07 Method calls [phase 3] · from URS-DAQ-12, URS-SYS-06, URS-SYS-18

- **FDS-CMP-07.1** When the service receives a method call request while the device is Connected, the service shall make the Method call on the server.
- **FDS-CMP-07.2** The service shall accept input arguments of every value kind of FDS-CMP-04 in a method call request.
- **FDS-CMP-07.3** The service shall return the output arguments of a Method call to the requester.
- **FDS-CMP-07.4** The service shall return the server status code of a Method call to the requester.
- **FDS-CMP-07.5** The service shall reply to a method call request within the reply deadline.
- **FDS-CMP-07.6** If the device is not Connected, then the service shall reject a method call request.
- **FDS-CMP-07.7** Where the Method call has a Structure value or an array of Structure values as argument, the service shall send it with the structure type of the server.
- **FDS-CMP-07.8** If the server has not answered a Method call by the reply deadline, then the service shall reply to the requester with the status Outcome unknown.
- **FDS-CMP-07.9** The service shall accept a method call request from TagService.
- **FDS-CMP-07.10** If the connection is lost before a Method call completes, then the service shall not repeat the Method call after reconnecting.
- **FDS-CMP-07.11** If the method path of a method call request does not resolve on the server, then the service shall reply Rejected with the reason UnknownMethod.
- **FDS-CMP-07.12** If an input argument of a method call request cannot be converted, then the service shall reply Rejected with the reason ConversionFailed.
- **FDS-CMP-07.13** The service shall accept a method call request that targets any method of an Interface.
- **FDS-CMP-07.14** If the server answers a Method call after the service replied Outcome unknown, then the service shall log an entry at severity Warning identifying the call.

### FDS-CMP-08 File transfer [on hold] · from URS-DAQ-12

- **FDS-CMP-08.1** When the service receives a request to read a Profile file, the service shall transfer the file through File transfer from the server.
- **FDS-CMP-08.2** When the service receives a request to write a Profile file, the service shall transfer the file through File transfer to the server.
- **FDS-CMP-08.3** When reading a file, the service shall read it in chunks until the end of the file.
- **FDS-CMP-08.4** When writing a file, the service shall write it in chunks until the end of the file.
- **FDS-CMP-08.5** When a file transfer ends, the service shall close the file on the server.
- **FDS-CMP-08.6** When a file write has ended without error, the service shall commit the file on the server.
- **FDS-CMP-08.7** The service shall report the result of each file transfer to the requester, with the server status code.
- **FDS-CMP-08.8** If a file transfer fails, then the service shall close the file on the server.
- **FDS-CMP-08.9** If a file is larger than 100 MB, then the service shall not transfer it.
- **FDS-CMP-08.10** If a file is larger than 100 MB, then the service shall reply to the requester with a rejection.
- **FDS-CMP-08.11** Where the File transfer option is on for the device, the service shall accept requests to read or write a Profile file.
- **FDS-CMP-08.12** If the File transfer option is off for the device, then the service shall reject a request to read or write a Profile file.
- **FDS-CMP-08.13** Where the File transfer option is not set for a device, the service shall use the value off.

### FDS-CMP-09 Security policy [phase 1] · from URS-SEC-03

- **FDS-CMP-09.1** Where no security policy is configured, the service shall keep the security behaviour of FDS-OPC.

### FDS-CMP-10 Facet-dependent behaviour · from URS-DAQ-12

- **FDS-CMP-10.1** If the server does not list a facet of the profile, then the service shall not make Method calls of that facet.
- **FDS-CMP-10.2** [on hold] If the server does not list a facet of the profile, then the service shall not do File transfers of that facet.
- **FDS-CMP-10.3** If the server does not list a facet of the profile, then the service shall not subscribe to events of that facet.
- **FDS-CMP-10.4** If a call or subscription is not attempted because of a missing facet, then the service shall log an entry naming the device and the facet.
- **FDS-CMP-10.5** If a method call request needs a facet of the profile that the server does not list, then the service shall reject it.
- **FDS-CMP-10.6** If a method call request needs a facet of the profile and the service has not read the facets of the server in the session, then the service shall reject it.

### FDS-CMP-11 Interface profile [phase 1] · from URS-DAQ-12

- **FDS-CMP-11.1** The service shall provide the Interface profile device setting with the value None and one value for each Companion profile.
- **FDS-CMP-11.2** Where the Interface profile of a device is not set, the service shall use the value None.
- **FDS-CMP-11.3** Where the Interface profile of a device is not None, the service shall apply this FDS to that device.
- **FDS-CMP-11.4** Where the Interface profile of a device is None, the service shall not do discovery for that device.
- **FDS-CMP-11.5** Where the Interface profile of a device is None, the service shall not subscribe to events for that device.
- **FDS-CMP-11.6** [phase 3] Where the Interface profile of a device is None, the service shall not make Method calls for that device.
- **FDS-CMP-11.7** [on hold] Where the Interface profile of a device is None, the service shall not do File transfers for that device.

### FDS-CMP-12 Watchdog [on hold] · from URS-DAQ-12

- **FDS-CMP-12.1** While the Watchdog of an Interface is active, the service shall call the watchdog reset method before the watchdog time elapses.
- **FDS-CMP-12.2** If a watchdog reset call fails, then the service shall log an entry at severity Error naming the device.
- **FDS-CMP-12.3** When the service makes a Good watchdog set call with a watchdog time > 0 on an Interface, the service shall treat the Watchdog of that Interface as active.
- **FDS-CMP-12.4** While the Watchdog of an Interface is active, the service shall call the watchdog reset method every half of the time set by its last Good watchdog set call.
- **FDS-CMP-12.5** When the session ends, the service shall treat the Watchdog of the Interface as not active.
- **FDS-CMP-12.6** If a watchdog reset call fails, then the service shall keep the Watchdog of that Interface active.

### FDS-CMP-13 Discovery on request · withdrawn
- ~~**FDS-CMP-13.1** When the service receives a Discover command while the device is Connected, the service shall discover the Interfaces and send a Discovery result message.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**FDS-CMP-13.2** If the service receives a Discover command while the device is not Connected, then the service shall log an entry at severity Warning and send no Discovery result message.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**FDS-CMP-13.3** If the service receives a Discover command for a device whose Interface profile is None, then the service shall log an entry at severity Warning and send no Discovery result message.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**FDS-CMP-13.4** The service shall provide the Automatic discovery device setting with the values on and off.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**FDS-CMP-13.5** Where Automatic discovery is not set for a device, the service shall use the value on.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).
- ~~**FDS-CMP-13.6** Where Automatic discovery is off for a device, the service shall not discover when a session is established or a Container changes.~~ Withdrawn (owner decision 2026-12-22: discovery is always automatic).

## Out of scope

- Being an OPC UA server — the service is a client only.
- History read from an Interface — history is owned by HistorianService.
- Acknowledge and Confirm of Conditions by SCADA users — owner decision 2026-12-16, alarm handling comes later.
- Keeping event records in the Event store — the EventService, [event-history.fds.md](../../../Scada.EventService/docs/specs/event-history.fds.md).
- Role check for method calls — not in this version, owner decision 2026-12-16.
- User confirmation and the audit trail record of a method call — done on the requester's side as for writes (URS-SYS-08, SYS-18).
- Events and method calls in opc-ua-device.fds.md Out of scope — this FDS lifts them for devices whose Interface profile is not None.
- Watching an Interface or Container that first appears in a repeated discovery — owner decision 2026-12-20, it is picked up at the next session.
- Condition states and a limit on the event rate — deferred, owner decision 2026-12-21 (phase 2 minimum).

## Open questions
- ~~**Q-05**~~ Resolved in 0.13.0: active state is the ActiveState, else Retain true means active (Terms, owner decision 2026-12-23).
- ~~**Q-06**~~ Resolved in 0.13.0: the Alarm queue holds 10,000 alarm change records (06.12, owner decision 2026-12-23).
- ~~**Q-04**~~ Resolved in 0.10.1: the Event queue holds 10,000 event records (05.18, owner decision 2026-12-22).
- ~~**Q-01**~~ Resolved in 0.2.0: Basic256 lines stay in euromap77.fds.md (owner decision 2026-12-21).
- ~~**Q-02**~~ Resolved in 0.2.0: cycle parameters event lines stay in euromap77.fds.md (owner decision 2026-12-21).
- ~~**Q-03**~~ Resolved in 0.2.0: temperature zone naming stays in euromap77.fds.md (owner decision 2026-12-21).

## Changelog
- 0.18.0 2026-12-26 @ivu — Owner request 2026-12-26: discovery lists Message and Severity of the base namespace (03.24).
- 0.17.0 2026-12-25 @ivu — Owner decision 2026-12-25: a rejected event subscription keeps the session without that Interface's events (05.24 replaces 05.8).

- 0.16.0 2026-12-25 @ivu — Owner decision 2026-12-25: discovery lists properties in the Variable list namespaces (03.23).
- 0.15.0 2026-12-23 @ivu — Owner decisions 2026-12-23: unreadable facets fail discovery (03.22), unconverted event field skipped and logged (05.22, 05.23), method call before facets read rejected (10.6).
- 0.14.0 2026-12-23 @ivu — Owner decisions 2026-12-23 (ADR-0007): facets no longer optional (10), 10.2 and watchdog (12) on hold, event-type-specific fields in the event record (05.21).
- 0.13.0 2026-12-23 @ivu — Owner decisions 2026-12-23 (ADR-0005): alarm change marking (05.20, 06.15), Q-05 and Q-06 resolved.
- 0.12.0 2026-12-23 @ivu — Owner decisions 2026-12-23 (ADR-0004 sections 3 and 4): Condition changes written as alarm change records into the Alarm store with Alarm queue (06.7 to 06.14), Q-05 active state, Q-06 queue size.
- 0.11.0 2026-12-22 @ivu — Owner decision 2026-12-22: failed Event store write logged at Warning (05.19).
- 0.10.1 2026-12-22 @ivu — Owner decision 2026-12-22: Q-04 resolved, Event queue of 10,000 event records (05.18).
- 0.10.0 2026-12-22 @ivu — Owner decision 2026-12-22 (ADR-0004): events and Conditions are written as event records into the Event store (05.12 to 05.17, 06.6 replace 05.3, 05.7, 05.10, 05.11, 06.2), Event message term removed, Q-04 Event queue size.
- 0.9.0 2026-12-22 @ivu — Owner decision 2026-12-22: Reconnect on failed discovery setting, default on (03.18 to 03.21 replace 03.17).
- 0.8.0 2026-12-22 @ivu — Owner decisions 2026-12-22: discovery is always automatic (group 13 and its terms withdrawn), nesting limit 10 (03.15), unreadable data type logged (03.16), failed first discovery fails the connection attempt (03.17).
- 0.7.0 2026-12-22 @ivu — Owner decision 2026-12-22: discovery on a Discover command, Automatic discovery setting (default on), new group 13, variables present in the Discovery result message (03.13, 03.14).
- 0.6.0 2026-12-21 @ivu — Owner decision (phase 3 review): a late Method call answer is logged at Warning (07.14).
- 0.5.0 2026-12-21 @ivu — Owner decision: 07.13 (any method of an Interface) moved from phase 4 to phase 3.
- 0.4.0 2026-12-21 @ivu — Owner decision: a server without condition refresh gets a Warning, not a failed connection (06.3 replaced by 06.4, 06.5), events sent in arrival order (05.11).
- 0.3.0 2026-12-21 @ivu — Owner decision, phase 2 minimum (log and throw): 05.6 replaced by 05.8, 05.4 by 05.10, added 05.9, 06.3, one Out-of-scope item.
- 0.2.0 2026-12-21 @ivu — Owner decisions: browse path failure is a tag error (02.8), ended discovery logged at Information (03.12), Q-01 … Q-03 resolved.
- 0.1.0 2026-12-21 @ivu — created from euromap77.fds.md 0.13.0 (owner decision: generic companion interfaces).
