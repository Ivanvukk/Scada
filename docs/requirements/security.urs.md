---
title: Security
level: URS
area: SEC
status: Draft
owner: "@ivu"
version: 0.1.1
last_updated: 2026-12-14
---

# Security — User Requirements

What Administrators and Process engineers need so that the communication between the system and its devices can be trusted, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Device credential:** a user name and password, or a certificate with its private key, by which the system logs in to a device.
- **Credential secret:** the password or private key of a device credential.
- **Device identity:** the proof by which a device shows the system that it is the device it claims to be.
- **Trusted device identity:** a device identity that an Administrator has marked as trusted.
- **System identity:** the proof by which the system shows a device that it is the SCADA system it claims to be.
- **Protected communication:** communication with a device that others on the network can neither read nor change unnoticed.
- **Insecure option:** a device setting that turns off the check of the device identity, turns off protected communication, or sends a credential secret without protected communication.

## Requirements

### Device credentials
- **URS-SEC-01** The Administrator shall be able to set the device credential that the system uses to log in to each device.
- **URS-SEC-02** The system shall not show any credential secret to any user (see Q-01).

### Trust between system and devices
- **URS-SEC-03** The Process engineer shall be able to require protected communication for each device.
- **URS-SEC-04** The Administrator shall be able to decide which device identities the system trusts.
- **URS-SEC-05** Where no insecure option is set for a device, if its device identity is not a trusted device identity, then the system shall not exchange values with it.
- **URS-SEC-06** The system shall present a system identity to each device, so that the device can decide whether to trust the system (see Q-04).

### Insecure options
- **URS-SEC-07** The system shall show the Administrator every device that has an insecure option set (see Q-02).

## Out of scope
- User accounts, roles, login, and the audit trail — covered by [system.urs.md](system.urs.md).
- Security settings inside the device itself — set on the device, outside the product.

## Open questions
- **Q-01** @ivu — Must credential secrets also be protected against people who can read the disk of a server of the system? Default: yes, the system stores credential secrets only in encrypted form, added as a new line.
- **Q-02** @ivu — May the Process engineer set insecure options, or only the Administrator? Default: the Process engineer, as for other device settings, with each change recorded under URS-SYS-19.
- ~~**Q-03**~~ Resolved 2026-12-14: insecure options raise no alarm and are shown to the Administrator with the status of each affected device, not to Operators.
- **Q-04** @ivu — Must the Administrator be warned before the system identity expires, and how early? Default: yes, at least 30 days before expiry, added as a new line.

## Changelog
- 0.1.1 2026-12-14 @ivu — Resolved Q-03 as decided by the owner: no alarm for insecure options, shown to the Administrator only. No requirement line changed.
- 0.1.0 2026-12-10 @ivu — Initial draft (drafted by urs-writer) of the minimal needs that parent the OPC UA device FDS groups 04, 07, 08, and 09, as decided by the owner on FDS Q-01. Insecure options are allowed but must be visible, as decided by the owner.
