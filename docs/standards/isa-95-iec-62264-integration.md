---
standard: ANSI/ISA-95 — Enterprise-Control System Integration
equivalent: IEC 62264
status: Not evaluated
owner: "@ivu"
last_updated: 2026-12-09
---

# ISA-95 / IEC 62264 — Enterprise–control system integration

## Summary
ISA-95 defines a **common model and vocabulary for how a plant's control systems connect to business systems** (ERP, MES). Its best-known part is the **functional hierarchy**:
- Level 0: the physical process.
- Level 1: sensing and actuation.
- Level 2: monitoring and control, which is where **SCADA** sits.
- Level 3: manufacturing operations (MES).
- Level 4: business planning (ERP).

It also defines object models for the information exchanged between levels: equipment, materials, personnel, production schedules, and performance. **B2MML** is an XML implementation of those models.

## Key content
- **Part 1:** models and terminology, including the functional hierarchy and the equipment hierarchy (enterprise → site → area → work center → work unit).
- **Part 2:** object model attributes.
- **Part 3:** activity models of manufacturing operations (production, maintenance, quality, inventory).
- **Part 4 and later:** objects and attributes for Level 3, and business-to-manufacturing transactions.

## Relevance for our system
- **Scoping:** it makes clear that we are a Level 2 system, and that production scheduling, quality management, and similar functions belong to Level 3. This is useful for Out of scope sections.
- **Equipment hierarchy:** using ISA-95 names (site, area, unit) for organizing devices and tags makes integration with an MES easier later.
- **External systems** (the "External system" term in the system URS): any MES/ERP interface would follow its models.

## What compliance would mean for us
- There is no certification. In practice: use the ISA-95 terms and equipment hierarchy in our data model, and follow its object models if we build an MES interface.
