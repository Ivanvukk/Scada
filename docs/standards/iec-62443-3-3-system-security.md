---
standard: IEC 62443-3-3 — Security for industrial automation and control systems, Part 3-3: System security requirements and security levels
status: Not evaluated
owner: "@ivu"
last_updated: 2026-12-09
---

# IEC 62443-3-3 — System security requirements and security levels

## Summary
IEC 62443-3-3 defines the **security requirements for a complete installed control system**, using the same seven foundational requirements and security levels (SL 1–4) as 62443-4-2. Its central idea is **zones and conduits**: group assets with the same security needs into zones, and protect the communication paths (conduits) between them. It is mainly the concern of the **system integrator and asset owner**, who design and run the installation.

## Key content
- **System requirements (SR):** grouped by FR 1–7, for example identification and authentication, use control, system integrity, data confidentiality, restricted data flow, timely response to events, and resource availability.
- **Requirement enhancements (RE)** raise a requirement to a higher security level.
- **Zones and conduits:** segmentation, with a target security level per zone.
- Related parts: **62443-3-2** (risk assessment, defining zones and target SLs) and **62443-2-1** (the asset owner's security program).

## Relevance for our system
- We don't install plants, so this is **not our compliance target directly**.
- But our product must let integrators build a 62443-3-3 compliant system: run in separate network zones, make communication paths (OPC UA, message broker, HTTPS) explicit and protectable, and provide audit logs and backups.
- Customers will often ask for a description of how the product fits zones and conduits.

## What compliance would mean for us
- No certification of our own. Instead, documentation and capabilities: a reference architecture with zones and conduits, a list of all ports and protocols, and a hardening guide. These usually come for free when targeting 62443-4-2.
