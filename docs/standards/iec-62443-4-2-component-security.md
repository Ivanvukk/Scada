---
standard: IEC 62443-4-2 — Security for industrial automation and control systems, Part 4-2: Technical security requirements for IACS components
status: Not evaluated
owner: "@ivu"
last_updated: 2026-12-09
---

# IEC 62443-4-2 — Technical security requirements for components

## Summary
IEC 62443-4-2 defines the **security capabilities a single component must have**, for example a software application, an embedded device, a host device, or a network device. The requirements are grouped under seven **foundational requirements (FR)** and graded by **security level (SL 1–4)**: the higher the level, the more capable the attacker the component must resist. SL2, protection against intentional attack with simple means, is the usual target for commercial products. It is the product-level counterpart of 62443-3-3, which covers the whole system.

## Foundational requirements
| FR | Topic | Examples |
|---|---|---|
| FR 1 | Identification and authentication control | Unique user accounts, password strength, authenticator management, certificate handling |
| FR 2 | Use control | Role-based authorization, session lock, audit records, concurrent session limits |
| FR 3 | System integrity | Communication integrity, protection from malicious code, software and firmware integrity, input validation |
| FR 4 | Data confidentiality | Encryption in transit and at rest, protection of secrets |
| FR 5 | Restricted data flow | Network segmentation support, zone boundaries |
| FR 6 | Timely response to events | Audit log access, continuous monitoring |
| FR 7 | Resource availability | DoS protection, backup and restore, least functionality |

## Security levels
- **SL1:** protection against casual or accidental violation.
- **SL2:** protection against intentional violation with simple means and low resources. This is the **common target**.
- **SL3:** protection against sophisticated means and moderate resources (IACS-specific skills).
- **SL4:** protection against sophisticated means and extended resources (for example nation-state attackers).

## Relevance for our system
- Every service is a "software application" component. Each would have to meet the component requirements (CR) for the chosen security level.
- It overlaps with decisions already made in the system URS: roles and access, audit trail, local user accounts, and no remote access.
- The OPC UA device service FDS already covers part of FR 1, FR 3 and FR 4 (certificates, security modes, authentication).

## What compliance would mean for us
- Choose a target SL. A gap analysis of every component requirement (CR) against our services.
- Turn the CRs for that level into URS and FDS requirements.
- Usually combined with 62443-4-1 for certification.
