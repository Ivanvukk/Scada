---
title: Moulding machine faceplate
level: URS
area: MLD
status: Draft
owner: "@ivu"
version: 0.3.0
last_updated: 2026-12-26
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
- **URS-MLD-09** The Operator shall be able to see on the faceplate all EUROMAP 77 data that the machine offers to the product, grouped by subject.
- **URS-MLD-10** The Operator shall be able to see for a machine state all states it can have and which one is active.
- **URS-MLD-11** The Operator shall be able to see on the faceplate the latest events of the machine.
- **URS-MLD-12** The Operator shall be able to see on the faceplate the latest alarms of the machine and whether each is active.

### Operating the machine
- **URS-MLD-05** The Operator shall be able to start, interrupt, and finish the active job from the faceplate.
- **URS-MLD-06** The Operator shall be able to make the machine stop at the end of the current cycle from the faceplate.
- **URS-MLD-07** The Operator shall be able to reset the job counters of the machine from the faceplate.
- **URS-MLD-08** The Operator shall be able to see whether each faceplate action was accepted by the machine.
- **URS-MLD-13** The Operator shall be able to enable and disable the automatic run of the machine from the faceplate.
- **URS-MLD-14** The Operator shall be able to release production on the machine and withdraw the release from the faceplate.
- **URS-MLD-15** The Operator shall be able to show a message on the machine's screen and clear it from the faceplate.
- **URS-MLD-16** The Operator shall be able to set the clock of the machine from the faceplate.

## Out of scope
- Machines without a EUROMAP 77 interface.
- Changing machine settings or recipes from the faceplate.
- Acknowledging alarms from the faceplate — a later step of [alarms.urs.md](alarms.urs.md).

## Open questions

## Changelog
- 0.3.0 2026-12-26 @ivu — Owner request 2026-12-26: latest events and alarms (11, 12), MES functions (13 to 16).
- 0.2.0 2026-12-26 @ivu — Owner request 2026-12-26: all data grouped by subject (09), all states with the active one (10).
- 0.1.0 2026-12-25 @ivu — Initial draft from the owner's request for a Moulding tab with a faceplate per EUROMAP 77 machine.
