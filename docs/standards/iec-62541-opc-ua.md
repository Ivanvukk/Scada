---
standard: IEC 62541 — OPC Unified Architecture (OPC UA)
status: Not evaluated
owner: "@ivu"
last_updated: 2026-12-09
---

# IEC 62541 — OPC UA

## Summary
IEC 62541 is the international standard version of **OPC UA**, the platform-independent protocol for industrial data exchange that is maintained by the OPC Foundation. It defines the information model, the services (read, write, subscriptions, browse), transport mappings, and a built-in **security model**: application authentication with X.509 certificates, message signing and encryption (security modes None / Sign / SignAndEncrypt with security policies), and user authentication (anonymous, user name, certificate, or token). **Profiles** define which features a client or server supports. The OPC Foundation offers **certification** of products with a compliance test tool.

## Key parts
- **Part 2 — Security model:** the threats it covers and the security architecture.
- **Part 4 — Services:** Session, Subscription, MonitoredItem, Read and Write services.
- **Part 6 — Mappings:** opc.tcp, HTTPS, WebSockets, and the security policies.
- **Part 7 — Profiles:** the feature sets that are tested in certification.
- **Part 12 — Discovery and global services:** certificate management (GDS) and trust lists.

## Relevance for our system
- The **OpcUaDeviceService is an OPC UA client**. Its FDS already covers certificates, security modes, server trust, and user authentication.
- Correct use of OPC UA security is a building block for IEC 62443-4-2 (FR 1, 3 and 4).
- Deprecated security policies (for example Basic128Rsa15 and Basic256) should not be used. The FDS currently leaves the policy choice open (Q-11).

## What compliance would mean for us
- **Option A:** follow the spec, use a certified SDK, and test interoperability against common servers. This is low effort.
- **Option B:** formal OPC Foundation certification of the client against a chosen client profile. This needs a membership and test lab fees.
