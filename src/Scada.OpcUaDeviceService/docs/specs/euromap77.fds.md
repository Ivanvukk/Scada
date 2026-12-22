---
title: EUROMAP 77 machine connection
level: FDS
area: EMAP
project: Scada.OpcUaDeviceService
parents: [URS-DAQ-01, URS-DAQ-02, URS-DAQ-12, URS-DAQ-17, URS-SYS-05, URS-SYS-06, URS-SYS-09, URS-SYS-15, URS-SYS-18, URS-SEC-03]
status: Draft
owner: "@ivu"
version: 0.17.0
last_updated: 2026-12-21
---

# EUROMAP 77 machine connection — Functional Design

This FDS lists what is specific to an injection moulding machine that offers a EUROMAP 77 interface, as one profile of the generic behaviour in [companion-interfaces.fds.md](companion-interfaces.fds.md). It extends [opc-ua-device.fds.md](opc-ua-device.fds.md) and does not repeat its lines. The phases are tagged on each group heading, as in the generic FDS. The watchdog methods SetWatchDogTime and ResetWatchDog are Optional in the OPC 40077 1.01 NodeSet, under MachineMESStatus/ProductionControl.

## Terms

Terms of [companion-interfaces.fds.md](companion-interfaces.fds.md) apply, and so do the terms of [opc-ua-device.fds.md](opc-ua-device.fds.md).

- **IMM:** injection moulding machine.
- **MES:** manufacturing execution system.
- **EUROMAP 77:** OPC 40077 v1.01, the OPC UA interface between an IMM and an MES.
- **EUROMAP 83:** OPC 40083 v1.03, the general OPC UA types for plastics and rubber machinery.
- **IMM interface:** an Interface of the EUROMAP 77 profile, named IMM_<Manufacturer>_<SerialNumber>.
- **Companion namespaces:** `http://opcfoundation.org/UA/DI/`, `http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/`, and `http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/`.
- **Logbook event:** an event of type LogbookEventType or one of its subtypes.
- **Cycle parameters event:** an event of type CycleParametersEventType or a machine-specific subtype, issued once per production cycle.

## Requirements

### FDS-EMAP-01 Namespace URI addressing [phase 1] · from URS-DAQ-02

- ~~**FDS-EMAP-01.1** Where a tag address uses namespace URI addressing, the service shall accept the namespace URI in place of a namespace index.~~ Moved to FDS-CMP-01.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-01.2** When a session is established, the service shall resolve each namespace URI of the active tags to the namespace index of that session.~~ Moved to FDS-CMP-01.2 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-01.3** If a namespace URI is not in the namespace table of the server, then the service shall publish that tag with Bad quality, the detection time as timestamp, and no value.~~ Moved to FDS-CMP-01.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-01.4** If a namespace URI is not in the namespace table of the server, then the service shall log an entry at severity Error identifying the tag.~~ Moved to FDS-CMP-01.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-01.5** If a namespace URI is not in the namespace table of the server, then the service shall keep acquiring all other active tags.~~ Moved to FDS-CMP-01.5 (owner decision 2026-12-21, generic companion interfaces).

### FDS-EMAP-02 Browse path addressing [phase 1] · from URS-DAQ-02

- ~~**FDS-EMAP-02.1** Where a tag address is a browse path, the service shall resolve it to a node relative to the IMM interface named in the address.~~ Moved to FDS-CMP-02.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-02.2** When a session is established, the service shall resolve the browse path of each active tag again.~~ Moved to FDS-CMP-02.2 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-02.3** If a browse path does not lead to exactly one node, then the service shall publish that tag with Bad quality, the detection time as timestamp, and no value.~~ Moved to FDS-CMP-02.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-02.4** If a browse path does not lead to exactly one node, then the service shall log an entry at severity Error identifying the tag.~~ Moved to FDS-CMP-02.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-02.5** If a browse path does not lead to exactly one node, then the service shall keep acquiring all other active tags.~~ Moved to FDS-CMP-02.5 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-02.6** The service shall accept a browse path in the Tag address in the syntax `imm=<IMM name>/<namespace URI>#<BrowseName>/…`, with one `/` between elements.~~ Moved to FDS-CMP-02.6 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-02.7** Where an element of a browse path is a plain name, the service shall use the namespace of the previous element for that name.~~ Moved to FDS-CMP-02.7 (owner decision 2026-12-21, generic companion interfaces).

### FDS-EMAP-03 Discovery [phase 1] · from URS-DAQ-12, URS-DAQ-17

- ~~**FDS-EMAP-03.1** When a session is established, the service shall find every IMM interface under the DeviceSet object of the server.~~ Moved to FDS-CMP-03.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-03.2** The service shall treat an instance of a subtype of IMM_MES_InterfaceType as an IMM interface.~~ Moved to FDS-CMP-03.2 (owner decision 2026-12-21, generic companion interfaces). Name in FDS-EMAP-03.15.
- ~~**FDS-EMAP-03.3** For each IMM interface found, the service shall read its MachineInformation.~~ Moved to FDS-CMP-03.3 (owner decision 2026-12-21, generic companion interfaces). Name in FDS-EMAP-03.16.
- ~~**FDS-EMAP-03.4** For each IMM interface found, the service shall list its present moulds, injection units, power units, and temperature zones.~~ Removed in 0.12.0 — TemperatureZones exists only under injection units and moulds. Replaced by 03.12 and 03.13.
- ~~**FDS-EMAP-03.5** When listing placeholder instances, the service shall treat a mould or an injection unit whose IsPresent value is false as not present.~~ Moved to FDS-CMP-03.4 (owner decision 2026-12-21, generic companion interfaces). Names in FDS-EMAP-03.18.
- ~~**FDS-EMAP-03.6** When a session is established, the service shall read the facets of the server from ServerProfileArray.~~ Moved to FDS-CMP-03.5 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-03.7** When the server announces a model change for a container of an IMM interface, the service shall repeat the discovery of that IMM interface.~~ Moved to FDS-CMP-03.6 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-03.8** When the NodeVersion of a container of an IMM interface changes, the service shall repeat the discovery of that IMM interface.~~ Moved to FDS-CMP-03.7 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-03.9** If the server has no IMM interface, then the service shall log an entry at severity Warning naming the device.~~ Removed in 0.1.0 — not yet accepted by the owner, proposed as a suggestion.
- ~~**FDS-EMAP-03.10** When discovery of the IMM interfaces completes, the service shall send a Discovery result message to ManagementService.~~ Moved to FDS-CMP-03.8 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-03.11** While the message broker is unavailable, the service shall drop each Discovery result message, as it does for tag values.~~ Moved to FDS-CMP-03.9 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-03.12** For each IMM interface found, the service shall list its present moulds, injection units, and power units.~~ Moved to FDS-CMP-03.10 (owner decision 2026-12-21, generic companion interfaces). Names in FDS-EMAP-03.17.
- **FDS-EMAP-03.13** For each present injection unit and mould, the service shall list its temperature zones, each named by the unit name and the zone name, as in `InjectionUnit_1/TemperatureZone_1`.
- ~~**FDS-EMAP-03.14** If the service cannot monitor the model changes or the NodeVersion of a container, then the service shall log an entry at severity Error naming the device.~~ Moved to FDS-CMP-03.11 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-03.15** Where the interface profile is EUROMAP 77, the interface type of the profile shall be IMM_MES_InterfaceType.
- **FDS-EMAP-03.16** Where the interface profile is EUROMAP 77, the identification object of the profile shall be MachineInformation.
- **FDS-EMAP-03.17** Where the interface profile is EUROMAP 77, the containers of the profile shall be Moulds, InjectionUnits, and PowerUnits.
- **FDS-EMAP-03.18** Where the interface profile is EUROMAP 77, the placeholder instances with an IsPresent value shall be the moulds and the injection units.
- **FDS-EMAP-03.19** Where the interface profile is EUROMAP 77, the Variable list shall hold the OPC 40077 and OPC 40083 variables of the IMM interface, mould, injection unit, temperature zone, and power unit.

### FDS-EMAP-04 Value kinds [phase 1] · from URS-DAQ-02, URS-SYS-09

- ~~**FDS-EMAP-04.1** The service shall read a Structure value of a type defined in the server, without a type definition configured in the service.~~ Removed in 0.2.0 — replaced by FDS-OPC-14.19, which applies to every device.
- ~~**FDS-EMAP-04.2** The service shall read an array value.~~ Removed in 0.2.0 — replaced by FDS-OPC-14.17, which applies to every device.
- ~~**FDS-EMAP-04.3** The service shall read an array of Structure values.~~ Removed in 0.2.0 — replaced by FDS-OPC-14.21, which applies to every device.
- ~~**FDS-EMAP-04.4** The service shall read an Enumeration value as its integer and its name.~~ Moved to FDS-CMP-04.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-04.5** The service shall deliver a bit-mask value of an OptionSet type as the JSON object `{ "value", "names" }`, with the integer and the names of the set bits.~~ Moved to FDS-CMP-04.2 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-04.6** The service shall deliver a multi-state discrete value as the JSON object `{ "value", "name" }`, with the name taken from its EnumValues property.~~ Moved to FDS-CMP-04.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-04.7** The service shall read a Duration value in milliseconds.~~ Moved to FDS-CMP-04.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-04.8** The service shall read an image value as a byte string.~~ Moved to FDS-CMP-04.5 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-04.9** For an analog item value, the service shall read its EngineeringUnits and EURange properties and deliver them in the Discovery result message only.~~ Moved to FDS-CMP-04.6 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-04.10** If the server changes a type definition of a structure or enumeration, then the service shall use the changed definition from the next session.~~ Removed in 0.1.0 — not yet accepted by the owner, proposed as a suggestion.
- ~~**FDS-EMAP-04.11** Where the interface profile is EUROMAP 77, the service shall publish an array value or a Structure value with quality Good, instead of Bad as in FDS-OPC-14.11 and FDS-OPC-14.12. (see Q-04, Q-05)~~ Removed in 0.1.0, replaced by FDS-OPC-14.17 and FDS-OPC-14.18, which apply to every device.
- ~~**FDS-EMAP-04.12** When a value is an Enumeration value, the service shall publish it as the JSON object `{ "value", "name" }`, with its integer and its name.~~ Moved to FDS-CMP-04.7 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-04.13** The service shall read the structure type definitions of the server, whether the server provides them as a DataTypeDefinition attribute or as a data type dictionary.~~ Moved to FDS-CMP-04.8 (owner decision 2026-12-21, generic companion interfaces).

### FDS-EMAP-05 Events [phase 2] · from URS-SYS-15, URS-DAQ-12

- ~~**FDS-EMAP-05.1** While the device is Connected, the service shall subscribe to events of each IMM interface found.~~ Moved to FDS-CMP-05.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-05.2** The service shall request only events of type LogbookEventType, CycleParametersEventType, and their subtypes.~~ Removed in 0.3.0 — replaced by FDS-EMAP-05.10 … 05.13.
- ~~**FDS-EMAP-05.3** The service shall send each Logbook event of every subtype it receives as an Event message.~~ Moved to FDS-CMP-05.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-05.4** The service shall send each Cycle parameters event it receives as an Event message.~~ Moved to FDS-CMP-05.3 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-05.5** [deferred] The service shall select the fields of a Cycle parameters event by browse path into the machine-specific subtype.
- **FDS-EMAP-05.6** [deferred] When discovery finds a machine-specific subtype of CycleParametersEventType, the service shall request the fields of that subtype.
- ~~**FDS-EMAP-05.7** The service shall include the event time, the severity, and the event type in each Event message.~~ Moved to FDS-CMP-05.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-05.8** When a session is established, the service shall renew the event subscription of each IMM interface.~~ Moved to FDS-CMP-05.5 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-05.9** If the server rejects the event subscription of an IMM interface, then the service shall log an entry at severity Error with the server status code.~~ Moved to FDS-CMP-05.6 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-05.10** The service shall request events of type LogbookEventType, CycleParametersEventType, and their subtypes.~~ Moved to FDS-CMP-05.2 (owner decision 2026-12-21, generic companion interfaces). Names in FDS-EMAP-05.16.
- **FDS-EMAP-05.11** [phase 4, optional] The service shall request events of type RequestProductionDatasetListEventType, RequestProductionDatasetReadEventType, and RequestProductionDatasetWriteEventType.
- **FDS-EMAP-05.12** [phase 4, optional] The service shall request events of type RequestJobListEventType, RequestCyclicJobListEventType, and RequestCyclicJobWriteEventType.
- **FDS-EMAP-05.13** [deferred] The service shall request events of type GeneralModelChangeEventType.
- ~~**FDS-EMAP-05.14** The service shall send each request event it receives as an Event message.~~ Moved to FDS-CMP-05.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-05.15** While the message broker is unavailable, the service shall drop each Event message, as it does for tag values.~~ Moved to FDS-CMP-05.7 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-05.16** Where the interface profile is EUROMAP 77, the event types of the profile shall include LogbookEventType and CycleParametersEventType.

### FDS-EMAP-06 Alarms and conditions [phase 2] · from URS-SYS-15, URS-DAQ-12

- **FDS-EMAP-06.1** The service shall receive Conditions of type MessageConditionType.
- **FDS-EMAP-06.2** The service shall receive Conditions of type HelpOffNormalAlarmType.
- **FDS-EMAP-06.3** The service shall receive Conditions of type MonitoredParameterAlarmType.
- **FDS-EMAP-06.4** [deferred] The service shall deliver the classification of a MessageConditionType Condition as an Enumeration value.
- **FDS-EMAP-06.5** [deferred] The service shall deliver the help text of a HelpOffNormalAlarmType Condition.
- **FDS-EMAP-06.6** [deferred] The service shall deliver the status and the input node of a MonitoredParameterAlarmType Condition.
- ~~**FDS-EMAP-06.7** When a session is established, the service shall request a condition refresh so that it knows the active Conditions.~~ Moved to FDS-CMP-06.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-06.8** The service shall send each Condition it receives as an Event message.~~ Moved to FDS-CMP-06.2 (owner decision 2026-12-21, generic companion interfaces).

### FDS-EMAP-07 Method calls [phase 3] · from URS-DAQ-12, URS-SYS-06, URS-SYS-18

- ~~**FDS-EMAP-07.1** When the service receives a method call request while the device is Connected, the service shall make the Method call on the server.~~ Moved to FDS-CMP-07.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.2** The service shall accept input arguments of every value kind of FDS-EMAP-04 in a method call request.~~ Moved to FDS-CMP-07.2 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.3** The service shall return the output arguments of a Method call to the requester.~~ Moved to FDS-CMP-07.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.4** The service shall return the server status code of a Method call to the requester.~~ Moved to FDS-CMP-07.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.5** The service shall reply to a method call request within the reply deadline.~~ Moved to FDS-CMP-07.5 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.6** If the device is not Connected, then the service shall reject a method call request.~~ Moved to FDS-CMP-07.6 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.7** If the server does not answer a Method call within the reply deadline, then the service shall reply with the status Outcome unknown.~~ Removed in 0.3.0 — replaced by FDS-EMAP-07.9.
- ~~**FDS-EMAP-07.8** Where the Method call has a Structure value or an array of Structure values as argument, the service shall send it with the structure type of the server.~~ Moved to FDS-CMP-07.7 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.9** If the server has not answered a Method call by the reply deadline, then the service shall reply to the requester with the status Outcome unknown.~~ Moved to FDS-CMP-07.8 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.10** The service shall accept a method call request from TagService.~~ Moved to FDS-CMP-07.9 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.11** If the connection is lost before a Method call completes, then the service shall not repeat the Method call after reconnecting.~~ Moved to FDS-CMP-07.10 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.12** [phase 4, optional] The service shall accept a method call request that targets any method of an IMM interface, including the job and production dataset methods.~~ Moved to FDS-CMP-07.13 (owner decision 2026-12-21, generic companion interfaces). Names in FDS-EMAP-07.15.
- ~~**FDS-EMAP-07.13** If the method path of a method call request does not resolve on the server, then the service shall reply Rejected with the reason UnknownMethod.~~ Moved to FDS-CMP-07.11 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-07.14** If an input argument of a method call request cannot be converted, then the service shall reply Rejected with the reason ConversionFailed.~~ Moved to FDS-CMP-07.12 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-07.15** [phase 4, optional] Where the interface profile is EUROMAP 77, the methods of an IMM interface shall include the job methods and the production dataset methods.

### FDS-EMAP-08 File transfer [on hold] · from URS-DAQ-12

- ~~**FDS-EMAP-08.1** When the service receives a request to read a production dataset, the service shall transfer the file through File transfer from the server.~~ Moved to FDS-CMP-08.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.2** When the service receives a request to write a production dataset, the service shall transfer the file through File transfer to the server.~~ Moved to FDS-CMP-08.2 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.3** When reading a file, the service shall read it in chunks until the end of the file.~~ Moved to FDS-CMP-08.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.4** When writing a file, the service shall write it in chunks until the end of the file.~~ Moved to FDS-CMP-08.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.5** When a file transfer ends, the service shall close the file on the server.~~ Moved to FDS-CMP-08.5 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.6** When a file write has ended without error, the service shall commit the file on the server.~~ Moved to FDS-CMP-08.6 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.7** The service shall report the result of each file transfer to the requester, with the server status code.~~ Moved to FDS-CMP-08.7 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.8** If a file transfer fails, then the service shall close the file on the server.~~ Moved to FDS-CMP-08.8 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.9** If a file is larger than the file size limit, then the service shall not transfer it. (see Q-10)~~ Removed in 0.1.0 — replaced by FDS-EMAP-08.10.
- ~~**FDS-EMAP-08.10** If a file is larger than 100 MB, then the service shall not transfer it.~~ Moved to FDS-CMP-08.9 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.11** If a file is larger than 100 MB, then the service shall reply to the requester with a rejection.~~ Moved to FDS-CMP-08.10 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.12** Where the File transfer option is on for the device, the service shall accept requests to read or write a production dataset.~~ Moved to FDS-CMP-08.11 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.13** If the File transfer option is off for the device, then the service shall reject a request to read or write a production dataset.~~ Moved to FDS-CMP-08.12 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-08.14** Where the File transfer option is not set for a device, the service shall use the value off.~~ Moved to FDS-CMP-08.13 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-08.15** Where the interface profile is EUROMAP 77, the profile files shall be the production datasets.

### FDS-EMAP-09 Security policy [phase 1] · from URS-SEC-03

- **FDS-EMAP-09.1** Where the security policy Basic256 is configured, the service shall open the secure channel with Basic256.
- **FDS-EMAP-09.2** Where the security mode is Sign and the security policy is Basic256, the service shall sign the messages of the secure channel.
- ~~**FDS-EMAP-09.3** While the security policy is Basic256, when a connection attempt starts, the service shall log a warning naming the device and stating that Basic256 is set. (see Q-11)~~ Removed in 0.1.0 — replaced by FDS-EMAP-09.5, accepted by the owner 2026-12-16.
- ~~**FDS-EMAP-09.4** Where no security policy is configured, the service shall keep the security behaviour of FDS-OPC.~~ Moved to FDS-CMP-09.1 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-09.5** While the security policy is Basic256, when a connection attempt starts, the service shall log a warning naming the device and stating that Basic256 is set.

### FDS-EMAP-10 Facet-dependent behaviour [phase 4, optional] · from URS-DAQ-12

- ~~**FDS-EMAP-10.1** If the server does not list the Jobs facet, then the service shall not make Method calls of that facet.~~ Moved to FDS-CMP-10.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-10.2** If the server does not list the ProductionDatasetManagement facet, then the service shall not make Method calls or File transfers of that facet.~~ Moved to FDS-CMP-10.1 and FDS-CMP-10.2 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-10.3** If the server does not list the Jobs facet, then the service shall not subscribe to events of that facet.~~ Moved to FDS-CMP-10.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-10.4** If the server does not list the ProductionDatasetManagement facet, then the service shall not subscribe to events of that facet.~~ Moved to FDS-CMP-10.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-10.5** If a call or subscription is not attempted because of a missing facet, then the service shall log an entry naming the device and the facet.~~ Moved to FDS-CMP-10.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-10.6** If a method call request needs a facet that the server does not list, then the service shall reject it.~~ Moved to FDS-CMP-10.5 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-10.7** Where the interface profile is EUROMAP 77, the mandatory facet of the profile shall be Basic.
- **FDS-EMAP-10.8** Where the interface profile is EUROMAP 77, the optional facets of the profile shall be Jobs and ProductionDatasetManagement.

### FDS-EMAP-11 Interface profile [phase 1] · from URS-DAQ-12

- ~~**FDS-EMAP-11.1** The service shall provide the Interface profile device setting with the values None and EUROMAP 77.~~ Moved to FDS-CMP-11.1 (owner decision 2026-12-21, generic companion interfaces). Value in FDS-EMAP-11.8.
- ~~**FDS-EMAP-11.2** Where the Interface profile of a device is not set, the service shall use the value None.~~ Moved to FDS-CMP-11.2 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-11.3** Where the Interface profile of a device is EUROMAP 77, the service shall apply this FDS to that device.
- ~~**FDS-EMAP-11.4** Where the Interface profile of a device is None, the service shall not do discovery for that device.~~ Moved to FDS-CMP-11.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-11.5** Where the Interface profile of a device is None, the service shall not subscribe to events for that device.~~ Moved to FDS-CMP-11.5 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-11.6** [phase 3] Where the Interface profile of a device is None, the service shall not make Method calls for that device.~~ Moved to FDS-CMP-11.6 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-11.7** [on hold] Where the Interface profile of a device is None, the service shall not do File transfers for that device.~~ Moved to FDS-CMP-11.7 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-11.8** The service shall provide the value EUROMAP 77 for the Interface profile device setting.

### FDS-EMAP-12 MES watchdog [phase 4, optional] · from URS-DAQ-12

- ~~**FDS-EMAP-12.1** While the MES watchdog of an IMM interface is active, the service shall call ResetWatchDog before the watchdog time elapses.~~ Moved to FDS-CMP-12.1 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-12.2** When SetWatchDogTime has been called on an IMM interface with a watchdog time > 0, the service shall treat the MES watchdog of that IMM interface as active.~~ Removed in 0.11.0 — replaced by FDS-EMAP-12.5.
- ~~**FDS-EMAP-12.3** While the MES watchdog of an IMM interface is active, the service shall call ResetWatchDog every half watchdog time, read from the IMM interface.~~ Removed in 0.11.0 — no NodeSet variable holds the watchdog time, replaced by FDS-EMAP-12.6.
- ~~**FDS-EMAP-12.4** If a ResetWatchDog call fails, then the service shall log an entry at severity Error naming the device.~~ Moved to FDS-CMP-12.2 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-12.5** When the service makes a Good SetWatchDogTime call with a watchdog time > 0 on an IMM interface, the service shall treat the MES watchdog of that IMM interface as active.~~ Moved to FDS-CMP-12.3 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-12.6** While the MES watchdog of an IMM interface is active, the service shall call ResetWatchDog every half of the time set by its last Good SetWatchDogTime call.~~ Moved to FDS-CMP-12.4 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-12.7** When the session ends, the service shall treat the MES watchdog of the IMM interface as not active.~~ Moved to FDS-CMP-12.5 (owner decision 2026-12-21, generic companion interfaces).
- ~~**FDS-EMAP-12.8** If a ResetWatchDog call fails, then the service shall keep the MES watchdog of that IMM interface active.~~ Moved to FDS-CMP-12.6 (owner decision 2026-12-21, generic companion interfaces).
- **FDS-EMAP-12.9** Where the interface profile is EUROMAP 77, the watchdog set method of the profile shall be SetWatchDogTime.
- **FDS-EMAP-12.10** Where the interface profile is EUROMAP 77, the watchdog reset method of the profile shall be ResetWatchDog.

## Out of scope

- Machine-specific variables in the Variable list — optional last phase, owner decision 2026-12-22.
- Out of scope items of [companion-interfaces.fds.md](companion-interfaces.fds.md) apply.
- EUROMAP 83 types and functions that EUROMAP 77 does not use — owner decision 2026-12-16, EUROMAP 83 is Selected only for what EUROMAP 77 uses.
- Authentication with the OPC40077 and OPC40077_read_only users — covered by FDS-OPC-09.2.
- OPC UA PubSub — EUROMAP 77 uses client-server access.
- Safety signals and direct movement control of the machine — excluded by EUROMAP 77 itself.
- Profiles other than EUROMAP 77 — not requested yet, each gets its own profile FDS.
- Machine-specific cycle parameter fields, condition-specific fields, and GeneralModelChange events as Event messages — deferred, owner decision 2026-12-21 (phase 2 minimum).

## Open questions

- ~~**Q-01**~~ Resolved in 0.2.0: URS-DAQ-12.
- ~~**Q-02**~~ Resolved in 0.2.0: EUROMAP 77 is Selected, EUROMAP 83 is Selected only for what EUROMAP 77 uses.
- ~~**Q-03**~~ Resolved in 0.2.0: same service, enabled per device by the Interface profile setting (group 11).
- ~~**Q-04**~~ Resolved in 0.2.0: JSON, enumeration as integer and name (FDS-OPC-14.17, 14.18, FDS-EMAP-04.12).
- ~~**Q-05**~~ Resolved in 0.2.0: arrays and structures are supported for every device (FDS-OPC-14.17 … 14.21).
- ~~**Q-06**~~ Resolved in 0.2.0: Discovery result message to ManagementService (FDS-EMAP-03.10).
- ~~**Q-07**~~ Resolved in 0.3.0: the service sends each event as an Event message, storage is done by a separate listener (FDS-EMAP-05.3, 05.4, 05.7, 05.14).
- ~~**Q-08**~~ Resolved in 0.3.0: Conditions are only read for now, alarm handling comes later.
- ~~**Q-09**~~ Resolved in 0.3.0: the product does the MES functions through request events, method calls, and the watchdog (FDS-EMAP-05.11 … 05.14, 07.12, 12.1).
- ~~**Q-10**~~ Resolved in 0.3.0: 100 MB (FDS-EMAP-08.10).
- ~~**Q-11**~~ Resolved in 0.3.0: Basic256 with Sign is supported because EUROMAP 77 requires it, through the Security policy setting (FDS-EMAP-09).
- ~~**Q-12**~~ Resolved in 0.3.0: a method call is handled and audited like a write (FDS-EMAP-07.9 … 07.11, Out of scope).
- ~~**Q-13**~~ Resolved in 0.4.0: the [S] items are checked against the official NodeSet files of OPC 40077 and OPC 40083 in the SDS run.
- ~~**Q-14**~~ Resolved in 0.4.0: both ways are supported (FDS-EMAP-04.13).
- ~~**Q-15**~~ Resolved in 0.3.0: no special handling, the service follows the address space of the server (Manufacturer as String or LocalizedText is converted by the general rules, type names come from the server).
- ~~**Q-16**~~ Resolved in 0.5.0: default accepted (FDS-EMAP-12.2, 12.3).
- ~~**Q-17**~~ Resolved in 0.6.0: off (FDS-EMAP-08.14).

## Changelog

- 0.17.0 2026-12-22 @ivu — Owner decision 2026-12-22: EUROMAP 77 Variable list (03.19, OPC 40077 and 40083), machine-specific variables in the optional last phase.
- 0.16.0 2026-12-21 @ivu — Owner decision, phase 2 minimum: tagged [deferred] 05.5, 05.6, 05.13, 06.4, 06.5, 06.6, one Out-of-scope item.
- 0.15.0 2026-12-21 @ivu — Owner decision: Out of scope item for other EUROMAP parts reworded to other profiles.
- 0.14.0 2026-12-21 @ivu — Owner decision: generic companion interfaces. Generic lines moved to FDS-CMP in companion-interfaces.fds.md and struck here, profile lines added (03.15 … 03.18, 05.16, 07.15, 08.15, 10.7, 11.8, 12.9).
- 0.13.0 2026-12-20 @ivu — Owner decisions: rejected model change or NodeVersion monitoring logged at Error (03.14), new IMM interfaces and containers not watched until the next session (Out of scope).
- 0.12.0 2026-12-20 @ivu — Owner decision: TemperatureZones is not a container, Container and Placeholder instance terms adjusted, 03.4 struck and replaced by 03.12, 03.13.
- 0.11.0 2026-12-20 @ivu — Owner decisions: SDS Q-05 rejection reasons (07.13, 07.14), Q-06 watchdog lifetime and Q-13 watchdog time source (12.5 … 12.8, 12.2 and 12.3 struck), file transfer on hold (08, 11.7, intro). 12.5 activates on a Good call only.
- 0.10.0 2026-12-20 @ivu — Owner decisions: Container term names the four objects (SDS Q-03), Enumeration JSON keys `{ "value", "name" }` (04.12).
- 0.9.0 2026-12-17 @ivu — Owner decisions from SDS Q-02, Q-03, Q-04, Q-08: browse path syntax (02.6, 02.7), Container term (03.7, 03.8), OptionSet and MultiState JSON (04.5, 04.6, 04.9), transient messages (03.11, 05.15).
- 0.8.0 2026-12-16 @ivu — Owner decision: 11.6 moved to phase 3 and 11.7 to phase 4 (optional), with the method calls and file transfer they gate.
- 0.7.0 2026-12-16 @ivu — Owner decision: four delivery phases tagged on group headings and on 05.11, 05.12, 07.12, phase 4 optional.
- 0.6.0 2026-12-16 @ivu — Owner decision Q-17: File transfer option off by default (08.14).
- 0.5.0 2026-12-16 @ivu — Owner decisions: Q-16 default (12.2, 12.3), failed reset logged (12.4), Conditions as Event messages (06.8), Basic256 warning (09.5), oversized file rejected (08.11), file transfer optional per device (08.12, 08.13, Q-17), role check of method calls not in this version.
- 0.4.0 2026-12-16 @ivu — Owner accepted the defaults of Q-13 (check [S] items against the NodeSet files in the SDS run) and Q-14 (both type definition ways, 04.13).
- 0.3.0 2026-12-16 @ivu — Owner answers Q-07 … Q-12, Q-15: Event messages (05.3, 05.4, 05.7), request events (05.10 … 05.14), method call like write (07.9 … 07.12), 08.10, watchdog (12.1), Q-16 added.
- 0.2.0 2026-12-16 @ivu — Owner decisions of 2026-12-16: URS-DAQ-12 parent, Q-01 … Q-06 resolved, 04.1 … 04.3 and 04.11 replaced by FDS-OPC-14.17 … 14.21, added 03.10, 04.12, group 11, one Out-of-scope item.
- 0.1.0 2026-12-16 @ivu — Initial draft from the EUROMAP 77 / 83 client capability analysis.
