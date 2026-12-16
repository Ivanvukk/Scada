# Standards register

Standards that may apply to the Scada system. One file per standard, each with a summary, its relevance for us, and what compliance would mean.

The owner decides per standard whether we target compliance. Until a standard is **Selected**, it is reference only: specs must not require compliance with it.

**Status values:** `Not evaluated` → `Selected` (we target compliance) → `Compliant` · or `Not targeted` (decided against, with reason).

| Standard | Topic | Status | File |
|---|---|---|---|
| ISA-18.2 / IEC 62682 | Alarm management | **Selected — first target** | [isa-18.2-iec-62682-alarm-management.md](isa-18.2-iec-62682-alarm-management.md) |
| IEC 62443-4-1 | Secure product development lifecycle | Not evaluated | [iec-62443-4-1-secure-development.md](iec-62443-4-1-secure-development.md) |
| IEC 62443-4-2 | Security capabilities of components | Not evaluated | [iec-62443-4-2-component-security.md](iec-62443-4-2-component-security.md) |
| IEC 62443-3-3 | System security requirements and levels | Not evaluated | [iec-62443-3-3-system-security.md](iec-62443-3-3-system-security.md) |
| EU Cyber Resilience Act | EU law: security of products with digital elements | Not evaluated | [eu-cyber-resilience-act.md](eu-cyber-resilience-act.md) |
| EU NIS2 Directive | EU law: cybersecurity of essential and important entities | Not evaluated | [eu-nis2-directive.md](eu-nis2-directive.md) |
| IEC 62541 (OPC UA) | OPC UA, incl. its security model | Not evaluated | [iec-62541-opc-ua.md](iec-62541-opc-ua.md) |
| ISA-101 | HMI design for process automation | Not evaluated | [isa-101-hmi.md](isa-101-hmi.md) |
| ISA-95 / IEC 62264 | Enterprise–control system integration | Not evaluated | [isa-95-iec-62264-integration.md](isa-95-iec-62264-integration.md) |
| EUROMAP 77 (OPC 40077) | Injection moulding machine to MES over OPC UA | **Selected** (2026-12-16) | [euromap-77-imm-mes.md](euromap-77-imm-mes.md) |
| EUROMAP 83 (OPC 40083) | General types for plastics and rubber machinery | **Selected — only as used by EUROMAP 77** (2026-12-16) | [euromap-83-general-types.md](euromap-83-general-types.md) |

**Deliberately excluded:**
- Industry-specific regulations: GAMP 5, FDA 21 CFR Part 11, EU GMP Annex 11 (pharma), and IEC 61850 / IEC 62351 (power utilities). We don't target a specific industry.
- Functional safety: IEC 61508 and IEC 61511. The SCADA system is not a safety system, and safety functions stay in the PLC or safety system.

> Summaries are written from general knowledge of these standards, not from the official texts. Before deciding on compliance, check the current edition and the exact clauses against the official document.
