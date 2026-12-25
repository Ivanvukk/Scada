---
title: Moulding machine faceplate
level: URS
area: MLD
status: Draft
owner: "@ivu"
version: 0.1.0
last_updated: 2026-12-25
---

# Moulding machine faceplate — User Requirements

What Operators need to follow and operate an injection moulding machine with a EUROMAP 77 interface from one screen, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Faceplate:** one screen for one machine that shows its EUROMAP 77 data and offers its EUROMAP 77 actions.
- **Active job:** the job the machine is running, as the machine reports it.

## Requirements

### Seeing the machine
- **URS-MLD-01** The Operator shall be able to open the faceplate of each machine with a EUROMAP 77 interface.
- **URS-MLD-02** The Operator shall be able to see on the faceplate the identification of the machine.
- **URS-MLD-03** The Operator shall be able to see on the faceplate the current machine status.
- **URS-MLD-04** The Operator shall be able to see on the faceplate the active job and its current job values.

### Operating the machine
- **URS-MLD-05** The Operator shall be able to start, interrupt, and finish the active job from the faceplate.
- **URS-MLD-06** The Operator shall be able to make the machine stop at the end of the current cycle from the faceplate.
- **URS-MLD-07** The Operator shall be able to reset the job counters of the machine from the faceplate.
- **URS-MLD-08** The Operator shall be able to see whether each faceplate action was accepted by the machine.

## Out of scope
- Machines without a EUROMAP 77 interface.
- Changing machine settings or recipes from the faceplate.
- Alarms of the machine — covered by [alarms.urs.md](alarms.urs.md).

## Open questions

## Changelog
- 0.1.0 2026-12-25 @ivu — Initial draft from the owner's request for a Moulding tab with a faceplate per EUROMAP 77 machine.
