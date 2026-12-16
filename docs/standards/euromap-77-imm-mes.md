---
standard: EUROMAP 77 (OPC 40077) — Data exchange between injection moulding machines and MES
status: Selected
owner: "@ivu"
last_updated: 2026-12-16
---

# EUROMAP 77 (OPC 40077) — IMM to MES

## Summary
EUROMAP 77 release 1.01 (2020-06) is the OPC UA companion specification for data exchange between injection moulding machines (IMM) and a manufacturing execution system (MES). It is identical to OPC 40077 v1.01 and VDMA 40077. It defines the `IMM_MES_InterfaceType` under the server's DeviceSet: machine information, configuration and status, moulds, injection units, power units, temperature zones, jobs, production datasets, logbook and cycle parameter events, and machine alarms. It builds on OPC 10000-100 (Devices) and EUROMAP 83 (OPC 40083).

## Profiles
- **Basic (mandatory):** the interface with all mandatory children. Needs the ComplexType, Standard Event Subscription, Method, and DI BaseDevice server facets.
- **Jobs (optional facet):** job management and cycle parameter events.
- **ProductionDatasetManagement (optional facet):** production dataset lists and file transfer.

## Relevance for our system
- The OpcUaDeviceService connects to injection moulding machines as an OPC UA client (URS-DAQ, owner decision 2026-12-16).
- The client capabilities are listed in `src/Scada.OpcUaDeviceService/docs/specs/euromap77.fds.md`.

## What compliance would mean for us
- The client supports what a EUROMAP 77 server offers in the Basic profile and the facets we choose.
- The standard defines no client profile, so compliance is shown by interoperability tests against EUROMAP 77 servers.

## Decision
- 2026-12-16 @ivu: Selected.

Source: https://reference.opcfoundation.org/specs/OPC-40077/full
