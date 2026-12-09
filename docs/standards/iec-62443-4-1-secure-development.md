---
standard: IEC 62443-4-1 — Security for industrial automation and control systems, Part 4-1: Secure product development lifecycle requirements
status: Not evaluated
owner: "@ivu"
last_updated: 2026-12-09
---

# IEC 62443-4-1 — Secure product development lifecycle

## Summary
IEC 62443-4-1 defines **how a product supplier must develop and maintain** an industrial automation product securely. It is about the development **process**, not the product's features: threat modeling, security requirements, secure design and coding, security testing, vulnerability handling, security updates, and user documentation for secure use. Suppliers are assessed against a **maturity level** (1 initial → 4 improving). Together with 62443-4-2, it is the basis of most product security certifications (for example ISASecure SDLA).

## Key practices
1. **Security management:** a defined secure-development process, roles, and training.
2. **Specification of security requirements:** the product's security context, threat model, and requirements.
3. **Secure by design:** defense in depth, least privilege, and attack surface reduction.
4. **Secure implementation:** coding standards and static analysis.
5. **Security verification and validation testing:** requirement tests, threat mitigation tests, fuzzing, and penetration tests.
6. **Management of security-related issues:** receiving, triaging, and fixing reported vulnerabilities.
7. **Security update management:** timely, verified patches, and their delivery.
8. **Security guidelines:** documentation for secure installation, operation, and decommissioning ("hardening guide").

## Relevance for our system
- It applies if the Scada system is delivered as a **product** to customers.
- It overlaps heavily with the **EU Cyber Resilience Act** obligations (vulnerability handling, updates, secure by default). Following 4-1 is a practical way to meet them.
- It affects the repository and CI, not only the code: the threat model, dependency scanning, SBOM, signed releases, and a security advisory process.

## What compliance would mean for us
- A documented development process with security activities at each step, and evidence for each one (reviews, test reports, threat model).
- A public vulnerability reporting channel and handling procedure.
- A hardening guide shipped with the product.
