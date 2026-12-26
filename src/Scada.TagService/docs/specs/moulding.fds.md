---
title: Moulding machine faceplate
level: FDS
area: MLD
project: Scada.TagService
parents: [URS-MLD-01, URS-MLD-02, URS-MLD-03, URS-MLD-04, URS-MLD-05, URS-MLD-06, URS-MLD-07, URS-MLD-08, URS-MLD-09, URS-MLD-10, URS-MLD-11, URS-MLD-12, URS-MLD-13, URS-MLD-14, URS-MLD-15, URS-MLD-16]
status: Draft
owner: "@ivu"
version: 0.5.0
last_updated: 2026-12-26
---

# Moulding machine faceplate — Functional Design

The Production UI shows one faceplate per EUROMAP 77 machine, with its identification, status, and job values, and calls its job actions through the TagService.

## Terms
- **TagService:** the service of [tag-watch.fds.md](tag-watch.fds.md).
- **Production UI:** the web UI of [production-ui.fds.md](../../../Scada.ProductionUi/docs/specs/production-ui.fds.md).
- **E77 device:** a configured device whose Interface profile is EUROMAP 77.
- **Machine description:** the latest machine description of a device.
- **Interface:** the EUROMAP 77 Interface object of the machine.
- **Moulding view:** the view of the Production UI that lists the E77 devices, opened by its Moulding tab.
- **Faceplate:** the page of the Production UI for one E77 device.
- **Field:** the faceplate entry for one variable of the Machine description.
- **Field tag:** the configured tag of the device whose address points at the variable of a field (FDS-MLD-05.9).
- **Action:** the method call to the machine that a faceplate button starts.
- **Product rejection:** the product refuses an action, for example because a facet is missing or the device is not connected.

## Requirements

### FDS-MLD-01 Moulding view · from URS-MLD-01
- **FDS-MLD-01.1** The Production UI shall list the E77 devices in the Moulding view.
- **FDS-MLD-01.2** When the Operator chooses a device in the Moulding view, the Production UI shall open the faceplate of that device.
- **FDS-MLD-01.3** The Production UI shall give each E77 device a faceplate page of its own.
- **FDS-MLD-01.4** The Production UI shall show the device name as the title of the faceplate.

### FDS-MLD-02 Data for the Production UI · from URS-MLD-01, URS-MLD-02, URS-MLD-03, URS-MLD-04
- **FDS-MLD-02.1** When the Production UI asks for the E77 devices, the TagService [PROPOSED] shall return the E77 devices.
- **FDS-MLD-02.2** When the Production UI asks for the Machine description of an E77 device, the TagService [PROPOSED] shall return it.

### FDS-MLD-03 Identification · from URS-MLD-02
- **FDS-MLD-03.1** The Production UI shall show on the faceplate each identification value of the Machine description, with its name.
- **FDS-MLD-03.2** If the device has no Machine description, then the Production UI shall show the text "No Machine description" on the faceplate and no action buttons.
- **FDS-MLD-03.3** Where a Machine description lists several Interfaces, the faceplate shall show and act on the first Interface only.
- **FDS-MLD-03.4** If the Machine description lists no Interface, then the Production UI shall show the faceplate as in FDS-MLD-03.2.

### FDS-MLD-04 Status and job sections · from URS-MLD-03, URS-MLD-04
- ~~**FDS-MLD-04.1** The Production UI shall show in a MachineStatus section of the faceplate each variable under MachineStatus, by name.~~ Replaced by FDS-MLD-10 (owner request 2026-12-26).
- ~~**FDS-MLD-04.2** The Production UI shall show in an ActiveJob section of the faceplate each variable under Jobs/ActiveJob, by name.~~ Replaced by FDS-MLD-10 (owner request 2026-12-26).
- ~~**FDS-MLD-04.3** The Production UI shall show in an ActiveJobValues section of the faceplate each variable under Jobs/ActiveJobValues, by name.~~ Replaced by FDS-MLD-10 (owner request 2026-12-26).

### FDS-MLD-05 Field values · from URS-MLD-03, URS-MLD-04
- **FDS-MLD-05.1** The Production UI shall show in each field the current value of its field tag.
- **FDS-MLD-05.2** If a field has no field tag, then the Production UI shall show the text "No tag" in the field.
- **FDS-MLD-05.3** If the current value of a field tag has Bad quality, then the Production UI shall show it as in FDS-TWT-03.3.
- **FDS-MLD-05.4** If the TagService holds no current value for a field tag, then the Production UI shall show it as in FDS-TWT-03.4.
- **FDS-MLD-05.5** The Production UI shall show an array or structure value in a field as in FDS-TWT-03.7.
- **FDS-MLD-05.6** The Production UI shall show times on the faceplate in the time zone of FDS-TWT-03.8.
- **FDS-MLD-05.7** The Production UI shall show in each field only the value, without a time of last update.
- **FDS-MLD-05.8** If several configured tags point at the variable of a field, then the Production UI shall use the first of them by name as the field tag.
- **FDS-MLD-05.9** The Production UI shall take as field tag only a configured tag of the faceplate's device whose address equals the address of the variable.

### FDS-MLD-06 Refresh · from URS-MLD-03, URS-MLD-04
- **FDS-MLD-06.1** While the faceplate is shown, the Production UI shall refresh the field values every 1 s.
- **FDS-MLD-06.2** When the faceplate opens, the Production UI shall load the Machine description and the configured tags once for that opening.

### FDS-MLD-07 Actions · from URS-MLD-05, URS-MLD-06, URS-MLD-07
- **FDS-MLD-07.1** The Production UI shall show on the faceplate the buttons Start job, Interrupt job, Finish job, Stop at cycle end, and Reset job counters.
- **FDS-MLD-07.2** When the Operator presses Start job, the TagService [PROPOSED] shall call StartJob on Jobs/ActiveJobValues of the Interface, with no arguments.
- **FDS-MLD-07.3** When the Operator presses Interrupt job, the TagService [PROPOSED] shall call InterruptJob on Jobs/ActiveJobValues of the Interface, with no arguments.
- **FDS-MLD-07.4** When the Operator presses Finish job, the TagService [PROPOSED] shall call FinishJob on Jobs/ActiveJobValues of the Interface, with no arguments.
- **FDS-MLD-07.5** When the Operator presses Stop at cycle end, the TagService [PROPOSED] shall call StopAtCycleEnd on Jobs/ActiveJobValues of the Interface, with no arguments.
- **FDS-MLD-07.6** When the Operator presses Reset job counters, the TagService [PROPOSED] shall call ResetJobCounters on Jobs/ActiveJobValues of the Interface, with no arguments.
- **FDS-MLD-07.7** When the Operator presses an action button, the Production UI shall request the action without asking for confirmation.
- **FDS-MLD-07.8** The TagService [PROPOSED] shall make each action call through the device service of the device.
- **FDS-MLD-07.9** The TagService [PROPOSED] shall wait up to 10 s for the reply to an action call, as the JobService does in FDS-JOB-08.1.
- **FDS-MLD-07.10** While an action call is running, the Production UI shall disable its button until the result is shown.

### FDS-MLD-08 Action result · from URS-MLD-08
- **FDS-MLD-08.1** When the machine answers an action with Good, the Production UI shall show on the faceplate that the action was accepted.
- **FDS-MLD-08.2** If the machine answers an action with a status other than Good, then the Production UI shall show it as failed with that status.
- **FDS-MLD-08.3** If an action gets a product rejection, then the Production UI shall show it as failed with the rejection reason.
- **FDS-MLD-08.4** If no reply to an action arrives within 10 s, then the Production UI shall show it as failed with "no reply in time".
- **FDS-MLD-08.5** The Production UI shall show an action result until the next action or until the Operator leaves the faceplate.
- **FDS-MLD-08.6** If the outcome of an action is unknown, then the Production UI shall show it as failed with "Outcome unknown".
- **FDS-MLD-08.7** The Production UI shall name the action in each action result.

### FDS-MLD-09 TagService not reachable or failing · from URS-MLD-01, URS-MLD-03, URS-MLD-04, URS-MLD-08
- **FDS-MLD-09.1** If the TagService cannot be reached, then the Production UI shall show this in the Moulding view and faceplate, as in FDS-TWT-06.1.
- **FDS-MLD-09.2** If the TagService returns a server error, then the Production UI shall show this in the Moulding view and faceplate, as in FDS-TWT-06.2.
- **FDS-MLD-09.3** While requests to the TagService keep failing, the Production UI shall show a single failure message on the faceplate, as in FDS-TWT-06.4.

### FDS-MLD-10 Data sections · from URS-MLD-03, URS-MLD-04, URS-MLD-09
- **FDS-MLD-10.1** The Production UI shall show each variable of the Interface in exactly one section of the faceplate, by name.
- **FDS-MLD-10.2** The Production UI shall show the sections in the order Status, Latest events, Latest alarms, Job counters, Active job, Job in preparation, Messages, Users, Identification, Configuration, and Other data.
- **FDS-MLD-10.3** The Status section shall show MachineMode, JobStatus, ProductionStatus, the machine's IsPresent, AutomaticRunEnabled, and ProductionReleasedByMES.
- **FDS-MLD-10.4** The Job counters section shall show the other variables under Jobs/ActiveJobValues.
- **FDS-MLD-10.5** The Active job section shall show the variables under Jobs/ActiveJob.
- **FDS-MLD-10.6** The Job in preparation section shall show the variables under Jobs/JobInPreparation.
- **FDS-MLD-10.7** The Messages section shall show the other variables under MachineMESStatus.
- **FDS-MLD-10.8** The Users section shall show the variables under MachineStatus/Users.
- **FDS-MLD-10.9** The Configuration section shall show the variables under MachineConfiguration and MachineMESConfiguration.
- **FDS-MLD-10.10** The Other data section shall show every variable that no other section shows.
- **FDS-MLD-10.11** Where the Machine description lists variables of other components, such as a mould, the Production UI shall show them in one section per component after Other data.
- **FDS-MLD-10.12** If a variable under MachineInformation is also an identification value, then the Production UI shall show only the identification value.
- **FDS-MLD-10.13** If a section has no variables, then the Production UI shall leave it out.

### FDS-MLD-11 Enumeration values · from URS-MLD-10
- **FDS-MLD-11.1** The Production UI shall show for MachineMode, JobStatus, and ProductionStatus every value of the OPC 40083 enumeration as text.
- **FDS-MLD-11.2** The Production UI shall highlight the current value among the values of FDS-MLD-11.1.
- **FDS-MLD-11.3** If the current value is not in the OPC 40083 enumeration, then the Production UI shall show its number after the values and highlight none of them.
- **FDS-MLD-11.4** The Production UI shall show any other enumeration value as its name, or as its number when the machine gives no name.
- **FDS-MLD-11.5** If FDS-MLD-05.2, 05.3, or 05.4 applies to a field of FDS-MLD-11.1, then the Production UI shall show that text in place of the values.

### FDS-MLD-12 Production control · from URS-MLD-13, URS-MLD-14, URS-MLD-08
- **FDS-MLD-12.1** The Production UI shall show on the faceplate the buttons Enable automatic run, Disable automatic run, Release production, and Withdraw production release.
- **FDS-MLD-12.2** When the Operator presses Enable automatic run, the TagService shall call EnableAutomaticRun on MachineMESStatus/ProductionControl of the Interface, with no arguments.
- **FDS-MLD-12.3** When the Operator presses Disable automatic run, the TagService shall call DisableAutomaticRun on MachineMESStatus/ProductionControl of the Interface, with no arguments.
- **FDS-MLD-12.4** When the Operator presses Release production, the TagService shall write true to the field tag of ProductionReleasedByMES.
- **FDS-MLD-12.5** When the Operator presses Withdraw production release, the TagService shall write false to the field tag of ProductionReleasedByMES.
- **FDS-MLD-12.6** If ProductionReleasedByMES has no field tag, then the Production UI shall show the action as failed with "No tag for ProductionReleasedByMES".
- **FDS-MLD-12.7** The rules of FDS-MLD-07.7 to 07.10 and FDS-MLD-08 for actions shall also apply to the actions of groups 12 and 13.

### FDS-MLD-13 Message and clock · from URS-MLD-15, URS-MLD-16, URS-MLD-08
- **FDS-MLD-13.1** The Production UI shall show on the faceplate the buttons Send message, Clear message, and Set clock.
- **FDS-MLD-13.2** When the Operator presses Send message, the Production UI shall ask for a text, a severity from 1 to 1000 with 500 as default, and an optional id.
- **FDS-MLD-13.3** When the Operator sends the message, the TagService shall call SetMESMessage on MachineMESStatus of the Interface with the id, text, and severity.
- **FDS-MLD-13.4** When the Operator presses Clear message, the TagService shall call ClearMESMessage on MachineMESStatus of the Interface, with no arguments.
- **FDS-MLD-13.5** When the Operator presses Set clock, the TagService shall call SetMachineTime on MachineConfiguration of the Interface with its own current time and time zone offset.

### FDS-MLD-14 Latest events and alarms · from URS-MLD-11, URS-MLD-12
- **FDS-MLD-14.1** The Production UI shall show on the faceplate the 10 latest event records of the machine, latest first, as FDS-EVT-04 returns them.
- **FDS-MLD-14.2** The Production UI shall show on the faceplate the 10 latest alarms of the machine, latest change first, as FDS-ALM-07 returns them.
- **FDS-MLD-14.3** The Production UI shall show each event with its device time, severity, event type name, and message.
- **FDS-MLD-14.4** The Production UI shall show each alarm with its device time, severity, message, and Active or Inactive, with Active highlighted.
- **FDS-MLD-14.5** While the faceplate is shown, the Production UI shall refresh both lists every 1 s.
- **FDS-MLD-14.6** If a machine has no events or alarms, then the Production UI shall show "No events" or "No alarms" in that list.
- **FDS-MLD-14.7** If the EventService or AlarmService cannot be reached or fails, then the Production UI shall show this in its list only and keep the entries shown last.

## Out of scope
- Machines without a EUROMAP 77 interface — excluded by the URS.
- Changing machine settings or recipes from the faceplate — excluded by the URS.
- Acknowledging alarms from the faceplate — a later step of the alarm requirements.
- The Moulding tab of the Production UI — see [production-ui.fds.md](../../../Scada.ProductionUi/docs/specs/production-ui.fds.md).

## Open questions
- ~~**Q-01** @ivu — What does the faceplate show when the device has no Machine description? Default: the text "No Machine description" and no buttons.~~ Decided 2026-12-25: default accepted, FDS-MLD-03.2.
- ~~**Q-02** @ivu — Which Interface is used when a Machine description lists several? Default: the first, as the JobService does.~~ Decided 2026-12-25: default accepted, FDS-MLD-03.3.
- ~~**Q-03** @ivu — Is a button disabled while its call is running? Default: yes, until the result is shown.~~ Decided 2026-12-25: default accepted, FDS-MLD-07.10.
- ~~**Q-04** @ivu — How long is an action result shown? Default: until the next action or leaving the page.~~ Decided 2026-12-25: default accepted, FDS-MLD-08.5.
- ~~**Q-05** @ivu — Does a field show the time of last update of its value? Default: no, only the value.~~ Decided 2026-12-25: default accepted, FDS-MLD-05.7.
- ~~**Q-06** @ivu — Which tag is the field tag when several configured tags point at one variable? Default: the first in the configured tag list.~~ Decided 2026-12-25: default accepted, FDS-MLD-05.8.
- ~~**Q-07** @ivu — When are the Machine description and configured tags loaded again? Default: each time the faceplate opens.~~ Decided 2026-12-25: default accepted, FDS-MLD-06.2.
- **Q-08** @ivu — Which severity does a new message have until the Operator changes it? Default: 500, the middle of 1 to 1000 (FDS-MLD-13.2).
- **Q-09** @ivu — Shall the events list leave out the cycle event that a machine sends in each cycle? Default: no, it shows every event (FDS-MLD-14.1).

## Changelog
- 0.5.0 2026-12-26 @ivu — Owner request 2026-12-26: production control (12), message and clock (13), latest events and alarms (14), Q-08, Q-09, 10.2 aligned.
- 0.4.0 2026-12-26 @ivu — Owner request 2026-12-26: all data in sections by subject (new group 10, 04.1 to 04.3 struck), enumerations with all values (new group 11).
- 0.3.0 2026-12-25 @ivu — Owner decisions 2026-12-25: device name as title (01.4), no Interface (03.4), field tag of own device by exact address, first by name (05.8, 05.9), unknown outcome (08.6), action named in result (08.7).
- 0.2.0 2026-12-25 @ivu — Owner decisions 2026-12-25: Q-01 to Q-07 defaults accepted (03.2, 03.3, 05.7, 05.8, 06.2, 07.10, 08.5), single failure message (09.3).
- 0.1.0 2026-12-25 @ivu — Initial draft from the owner decisions 2026-12-25: FDS-MLD-01 to 09, Q-01 to Q-07.
