---
standard: Regulation (EU) 2024/2847 — Cyber Resilience Act (CRA)
type: EU law (regulation, directly applicable in all member states)
status: Not evaluated
owner: "@ivu"
last_updated: 2026-12-09
---

# EU Cyber Resilience Act (CRA)

## Summary
The CRA is an **EU law**, not a voluntary standard. It sets mandatory cybersecurity requirements for **products with digital elements** (hardware and software) placed on the EU market. Manufacturers must design products to be secure by default, handle vulnerabilities for the product's support period, deliver security updates, document components (SBOM), and report actively exploited vulnerabilities and severe incidents to the authorities. Conformity is shown by CE marking. Depending on the product category, this is by self-assessment or by third-party assessment. Harmonized standards, expected to draw on IEC 62443, will give presumption of conformity.

## Timeline
The dates are approximate; check them against the official text.
- **Entered into force:** December 2024.
- **Reporting obligations** (actively exploited vulnerabilities, severe incidents): from **September 2026**. These **already apply**.
- **Full application** (all essential requirements, CE marking): from **December 2027**.

## Key obligations for manufacturers
- **Essential security requirements:** secure by default configuration, protection against unauthorized access, data confidentiality and integrity, minimal attack surface, security logging, and secure updates.
- **Vulnerability handling:** an SBOM, a coordinated vulnerability disclosure policy, free and timely security updates, and a support period of at least 5 years in most cases.
- **Reporting:** to the CSIRT and ENISA within **24 h** (early warning) and **72 h** (notification) for actively exploited vulnerabilities and severe incidents.
- **Documentation:** a risk assessment, technical documentation, and an EU declaration of conformity.

## Relevance for our system
- It applies **if the Scada system is sold or otherwise made available on the EU market** as a product, open source excepted under conditions. It doesn't apply if it is only used in-house.
- Industrial control software may fall into an "important" or "critical" product category that needs stricter conformity assessment. Check the annexes for our exact category.
- It overlaps heavily with IEC 62443-4-1 (process) and 62443-4-2 (capabilities).

## What compliance would mean for us
- Decide first whether the product is placed on the EU market. That determines whether the CRA applies at all.
- If it applies: SBOM generation in CI, a vulnerability disclosure policy, a defined support period, an incident reporting procedure, secure defaults, and CE conformity documentation.
