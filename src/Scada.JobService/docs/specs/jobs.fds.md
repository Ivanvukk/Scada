---
title: Production jobs
level: FDS
area: JOB
project: Scada.JobService
parents: [URS-JOB-01, URS-JOB-02, URS-JOB-03, URS-JOB-04, URS-JOB-05, URS-JOB-06, URS-JOB-07, URS-JOB-08, URS-JOB-09, URS-JOB-10, URS-JOB-11, URS-JOB-12]
status: Draft
owner: "@ivu"
version: 0.4.0
last_updated: 2026-12-26
---

# Production jobs — Functional Design

The JobService stores production jobs, offers them to the UI, and sends a job to the Interface of its machine as the EUROMAP 77 job data, as in [jobs.urs.md](../../../../docs/requirements/jobs.urs.md) and [ADR-0008](../../../../docs/adr/0008-production-ui-and-job-service.md).

## Terms
"The UI" is the Production UI of [production-ui.fds.md](../../../Scada.ProductionUi/docs/specs/production-ui.fds.md). Job, planned day, and sending a job have the meaning given in [jobs.urs.md](../../../../docs/requirements/jobs.urs.md).

- **Jobs view:** the view of the UI that shows and edits jobs, opened by its Jobs tab.
- **Job data:** the content of a job as listed in FDS-JOB-01.
- **Device data:** the device list, the Interface profile, and the machine description of a device, which the JobService reads from the ManagementService when it needs them.
- **Interface:** the EUROMAP 77 Interface object of the machine.
- **Send state:** one of Not sent, Sent, or Send failed.
- **Send:** the user action that sends one job to its device.
- **Device reply:** the answer of the device to the method call that sends the job data.
- **Send day:** the user action that sends the jobs of the shown day, as one list per device.
- **Job list:** the jobs of one device on one day, in planned start order, as the input JobList of the method SendCyclicJobList.
- **Recipe:** a production dataset stored on the machine (EUROMAP 77).
- **List element fields:** the fields of a CyclicJobListElementType (OPC 40083 GeneralTypes), in this order: JobName, JobDescription, JobClassification, CustomerName, ProductionDatasetName, ProductionDatasetDescription, Material, ProductName, ProductDescription, JobPriority, PlannedStart, PlannedProductionTime, LatestEnd, NominalParts, NominalBoxParts, ExpectedCycleTime, MouldId, NumCavities.

## Requirements

### FDS-JOB-01 Job data · from URS-JOB-01
- **FDS-JOB-01.1** A job shall hold a device and a planned day, which is a calendar date.
- **FDS-JOB-01.2** A job shall hold a job name, which is required.
- **FDS-JOB-01.3** A job shall hold the optional texts job description, customer name, production dataset name, and production dataset description.
- **FDS-JOB-01.4** A job shall hold one material, one product name, and one product description, each an optional text.
- **FDS-JOB-01.5** A job shall hold the yes or no value continue at job end.
- **FDS-JOB-01.6** A job shall hold nominal parts, which is required and is a whole number of 0 or more.
- **FDS-JOB-01.7** A job shall hold nominal box parts, which is a whole number of 0 or more.
- **FDS-JOB-01.8** A job shall hold an expected cycle time, which is a number of seconds of 0 or more.
- **FDS-JOB-01.9** A job shall hold a mould id as an optional text.
- **FDS-JOB-01.10** A job shall hold a number of cavities, which is a whole number of 0 or more.
- **FDS-JOB-01.11** When an optional text is not given, the JobService shall store it as empty.
- **FDS-JOB-01.12** When an optional number is not given, the JobService shall store it as 0.
- **FDS-JOB-01.13** A job shall hold a planned start time, which is a time of day on its planned day, in minutes (hh:mm), and is required.

### FDS-JOB-02 Create a job · from URS-JOB-01
- **FDS-JOB-02.1** When the UI asks to create a job with valid job data, the JobService shall store the job.
- **FDS-JOB-02.2** When the JobService stores a new job, it shall give the job the send state Not sent.
- **FDS-JOB-02.3** When the JobService stores a new job, it shall return the stored job to the UI.
- **FDS-JOB-02.4** If the job data lacks a job name, then the JobService shall reject the request and name the missing job name.
- **FDS-JOB-02.5** If the job data lacks nominal parts, then the JobService shall reject the request and name the missing nominal parts.
- **FDS-JOB-02.6** If a number in the job data is below 0 or not a whole number where one is required, then the JobService shall reject the request and name that value.
- **FDS-JOB-02.7** If the job data lacks the device or the planned day, then the JobService shall reject the request and name the missing value.
- **FDS-JOB-02.8** If the device of the job is not configured in the ManagementService, then the JobService shall reject the request and say that the device is unknown.
- **FDS-JOB-02.9** If the job data lacks the planned start time, then the JobService shall reject the request and name the missing planned start time.
- **FDS-JOB-02.10** If the planned start time is not a time of day in minutes (hh:mm), then the JobService shall reject the request and name the planned start time.

### FDS-JOB-03 Change a job · from URS-JOB-02
- **FDS-JOB-03.1** When the UI asks to change a job with valid job data, the JobService shall store the new job data.
- **FDS-JOB-03.2** When the JobService changes a job, it shall keep the send state of the job as it was.
- **FDS-JOB-03.3** The JobService shall allow changing a job in each send state.
- **FDS-JOB-03.4** If the changed job data is not valid, then the JobService shall reject the request, as FDS-JOB-02.4 to 02.10 state, and keep the job as it was.
- **FDS-JOB-03.5** If the job to change does not exist, then the JobService shall answer the UI that the job does not exist.

### FDS-JOB-04 Delete a job · from URS-JOB-03
- **FDS-JOB-04.1** When the UI asks to delete a job, the JobService shall remove the job.
- **FDS-JOB-04.2** The JobService shall allow deleting a job in each send state.
- **FDS-JOB-04.3** If the job to delete does not exist, then the JobService shall answer the UI that the job does not exist.

### FDS-JOB-05 View jobs · from URS-JOB-04, URS-JOB-05, URS-JOB-08
- **FDS-JOB-05.1** When the UI asks for one job, the JobService shall return its job data and its send state.
- **FDS-JOB-05.2** When the UI asks for the jobs of a planned day, the JobService shall return all jobs of that day, for all devices.
- **FDS-JOB-05.3** When the UI asks for the jobs of a planned day, the JobService shall return for each job its job data and its send state.
- **FDS-JOB-05.4** If the job asked for does not exist, then the JobService shall answer the UI that the job does not exist.
- **FDS-JOB-05.5** The JobService shall keep the jobs when it restarts.
- **FDS-JOB-05.6** When the UI asks for the devices, the JobService shall return the id and the name of each device configured in the ManagementService.
- **FDS-JOB-05.7** When the UI asks for the jobs of a planned day, the JobService shall return them ordered by planned start time, then by job name.

### FDS-JOB-06 Sending a job · from URS-JOB-06
- **FDS-JOB-06.1** When the UI asks to send a job, the JobService shall call the method SetCyclicJobData of the JobInPreparation object under the Jobs object of the Interface of the job's device.
- **FDS-JOB-06.2** The JobService shall send the 14 inputs of SetCyclicJobData in this order: JobName, JobDescription, CustomerName, ProductionDatasetName, ProductionDatasetDescription, Material, ProductName, ProductDescription, ContinueAtJobEnd, NominalParts, NominalBoxParts, ExpectedCycleTime, MouldId, NumCavities.
- **FDS-JOB-06.3** The JobService shall send Material, ProductName, and ProductDescription each as an array of String with one element.
- **FDS-JOB-06.4** The JobService shall send ContinueAtJobEnd as a Boolean, NominalParts as a UInt64, NominalBoxParts as a UInt64, and NumCavities as a UInt32.
- **FDS-JOB-06.5** The JobService shall send ExpectedCycleTime as a Duration in milliseconds, converted from the seconds of the job.
- **FDS-JOB-06.6** The JobService shall send the job to the device service of the job's device itself, with no other service in between.
- **FDS-JOB-06.7** When the JobService sends a job, it shall call no method that starts the job.
- **FDS-JOB-06.8** The JobService shall allow sending a job in each send state.
- **FDS-JOB-06.9** The JobService shall allow sending a job again after it was sent.
- **FDS-JOB-06.10** The JobService shall send the job data as stored at the moment the user asks to send.

### FDS-JOB-07 Send preconditions · from URS-JOB-06
- **FDS-JOB-07.1** The JobService shall send a job only to a device whose Interface profile, read from the ManagementService, is EUROMAP 77.
- **FDS-JOB-07.2** The JobService shall send a job only to a device for which the ManagementService holds a machine description with at least one Interface.
- **FDS-JOB-07.3** When a machine description has several Interfaces, the JobService shall use the first Interface of the machine description.
- **FDS-JOB-07.4** If the device of the job does not have the Interface profile EUROMAP 77, then the JobService shall set the send state to Send failed with that reason, without sending.
- **FDS-JOB-07.5** If the ManagementService holds no machine description with an Interface for the device, then the JobService shall set the send state to Send failed with that reason, without sending.
- **FDS-JOB-07.6** If the job to send does not exist, then the JobService shall answer the UI that the job does not exist.

### FDS-JOB-08 Send result · from URS-JOB-07
- **FDS-JOB-08.1** The JobService shall wait up to 10 s for the device reply.
- **FDS-JOB-08.2** When the device reply is Good, the JobService shall set the send state of the job to Sent.
- **FDS-JOB-08.3** When the send state becomes Sent, the JobService shall store the time of the successful send.
- **FDS-JOB-08.4** If the device rejects the call, then the JobService shall set the send state to Send failed with the rejection as the reason.
- **FDS-JOB-08.5** If the device reply has a Bad status, then the JobService shall set the send state to Send failed with that status as the reason.
- **FDS-JOB-08.6** If the outcome of the call is unknown, then the JobService shall set the send state to Send failed with that as the reason.
- **FDS-JOB-08.7** If the device does not reply within 10 s, then the JobService shall set the send state to Send failed with "no reply in time" as the reason.
- **FDS-JOB-08.8** When the send state becomes Send failed, the JobService shall store the reason.
- **FDS-JOB-08.9** When the send is done, the JobService shall return the job with its new send state to the UI.
- **FDS-JOB-08.10** When a send state becomes Sent, the JobService shall drop the earlier reason of a failed send.
- **FDS-JOB-08.11** When a send state becomes Send failed, the JobService shall drop the earlier time of a successful send.

### FDS-JOB-09 Jobs view · from URS-JOB-04, URS-JOB-05, URS-JOB-08
- **FDS-JOB-09.1** The UI shall show the Jobs view in its Jobs tab.
- **FDS-JOB-09.2** When the Jobs view opens, the UI shall show the jobs of today as a table.
- **FDS-JOB-09.3** The UI shall show in the Jobs table the columns job name, device, nominal parts, and send state.
- **FDS-JOB-09.4** The UI shall show the chosen day above the Jobs table.
- **FDS-JOB-09.5** When the user presses Previous day, the UI shall show the jobs of the day before the chosen day.
- **FDS-JOB-09.6** When the user presses Next day, the UI shall show the jobs of the day after the chosen day.
- **FDS-JOB-09.7** When the user picks a day, the UI shall show the jobs of that day.
- **FDS-JOB-09.8** When the user presses Refresh in the Jobs view, the UI shall load the Jobs table again.
- **FDS-JOB-09.9** The UI shall not reload the Jobs table on its own.
- **FDS-JOB-09.10** If there are no jobs on the chosen day, then the UI shall show "No jobs" instead of an empty table.
- **FDS-JOB-09.11** While the UI loads the Jobs table, the UI shall show "Loading…" in the Jobs view.
- **FDS-JOB-09.12** If the jobs cannot be loaded, then the UI shall show in the Jobs view that the request failed, as FDS-PUI-02.2 (production-ui.fds.md) states.
- **FDS-JOB-09.13** The UI shall show a device in the Jobs view by its name from the device list of FDS-JOB-05.6.
- **FDS-JOB-09.14** If a device is not in the device list of FDS-JOB-05.6, then the UI shall show its device id.
- **FDS-JOB-09.15** The UI shall show the send state Sent with the time of the send in the local time of the browser.
- **FDS-JOB-09.16** The UI shall name the time zone in the header of the send state column.
- **FDS-JOB-09.17** The UI shall show the send state Send failed with its reason.
- **FDS-JOB-09.18** The UI shall show in the Jobs table a Start column with the planned start time.
- **FDS-JOB-09.19** The UI shall keep the Jobs table in the order of FDS-JOB-05.7.

### FDS-JOB-10 Job actions in the UI · from URS-JOB-01, URS-JOB-02, URS-JOB-03, URS-JOB-04, URS-JOB-06, URS-JOB-07
- **FDS-JOB-10.1** The UI shall offer a New job action in the Jobs view.
- **FDS-JOB-10.2** When the user chooses New job, the UI shall show a form with all job data, with the chosen day as the planned day.
- **FDS-JOB-10.3** The UI shall offer in the form of FDS-JOB-10.2 a choice of the device from the configured devices.
- **FDS-JOB-10.4** When the user saves a valid new job, the UI shall show the job in the Jobs table of its planned day.
- **FDS-JOB-10.5** When the user chooses a job in the Jobs table, the UI shall show all job data and the send state of the job.
- **FDS-JOB-10.6** The UI shall offer an Edit action for each job in the Jobs table.
- **FDS-JOB-10.7** When the user saves a changed job, the UI shall show the changed job data in the Jobs table.
- **FDS-JOB-10.8** The UI shall offer a Delete action for each job in the Jobs table.
- **FDS-JOB-10.9** When the user chooses Delete, the UI shall ask for confirmation before it asks the JobService to delete the job.
- **FDS-JOB-10.10** When the user confirms the deletion, the UI shall remove the job from the Jobs table.
- **FDS-JOB-10.11** The UI shall offer a Send action for each job in the Jobs table.
- **FDS-JOB-10.12** When the user chooses Send, the UI shall ask the JobService to send the job.
- **FDS-JOB-10.13** While a send is running, the UI shall show that the job is being sent.
- **FDS-JOB-10.14** When a send is done, the UI shall show the new send state of the job.
- **FDS-JOB-10.15** If the JobService rejects job data, then the UI shall show the rejection in the form and keep the entered values.
- **FDS-JOB-10.16** If the UI cannot reach the JobService, then the UI shall show in the Jobs view that the request failed.

### FDS-JOB-11 Send day · from URS-JOB-09
- **FDS-JOB-11.1** The UI shall offer a Send day action in the Jobs view for the shown day.
- **FDS-JOB-11.2** When the user chooses Send day, the UI shall ask the JobService to send the jobs of the shown day.
- **FDS-JOB-11.3** When the user asks to send a day, the JobService shall call SendCyclicJobList of the Jobs object of the Interface once for each device with jobs on that day.
- **FDS-JOB-11.4** The JobService shall send all jobs of the device on that day as the input JobList, in planned start order.
- **FDS-JOB-11.5** The JobService shall send each element of the JobList as a CyclicJobListElementType with the List element fields.
- **FDS-JOB-11.6** The JobService shall map the job fields of a list element as FDS-JOB-06.3 to 06.5 state.
- **FDS-JOB-11.7** The JobService shall send PlannedStart as a DateTime made from the planned day and the planned start time.
- **FDS-JOB-11.8** The JobService shall send JobClassification and JobPriority as empty texts.
- **FDS-JOB-11.9** The JobService shall send PlannedProductionTime as a Duration of 0.
- **FDS-JOB-11.10** The JobService shall send LatestEnd as the OPC UA null DateTime.
- **FDS-JOB-11.11** The JobService shall apply the preconditions of FDS-JOB-07 to each device of the day.
- **FDS-JOB-11.12** If a device fails a precondition, then the JobService shall set Send failed with that reason on all its jobs of the day.
- **FDS-JOB-11.13** If a device fails a precondition, then the JobService shall still send the jobs of the other devices.
- **FDS-JOB-11.14** The JobService shall set the send state of each job of a list from the device reply to the list call, by the result rules of FDS-JOB-08.
- **FDS-JOB-11.15** If the device does not have the method SendCyclicJobList, then the JobService shall set Send failed with "Machine does not support job lists" on all its jobs of the day.
- **FDS-JOB-11.16** When the JobService sends a day, it shall call no method that starts a job.
- **FDS-JOB-11.17** While Send day is running, the UI shall show "Sending…" in the Jobs view.
- **FDS-JOB-11.18** When Send day is done, the UI shall load the Jobs table again.

### FDS-JOB-12 Recipes · from URS-JOB-10
- **FDS-JOB-12.1** When the UI asks for the recipes of a device, the JobService shall call the method GetProductionDatasetList of the ProductionDatasetLists object under the ProductionDatasetManagement object of the Interface of the device.
- **FDS-JOB-12.2** The JobService shall call GetProductionDatasetList with NameFilter and MouldId empty.
- **FDS-JOB-12.3** The JobService shall return the Name and the Description of each ProductionDatasetInformationType element of the reply.
- **FDS-JOB-12.4** Once a device is chosen in the job form, the UI shall offer the recipes of the device in the Production dataset name field.
- **FDS-JOB-12.5** The UI shall accept free text in the Production dataset name field.
- **FDS-JOB-12.6** When the user picks a recipe, the UI shall set the production dataset name and the production dataset description of the job to its Name and Description.
- **FDS-JOB-12.7** If the recipes cannot be read, then the UI shall show "Recipes not available" at the Production dataset name field.
- **FDS-JOB-12.8** If the recipes cannot be read, then the UI shall keep accepting free text in the Production dataset name field.

### FDS-JOB-13 Job progress · from URS-JOB-11
- **FDS-JOB-13.1** The UI shall show in the Jobs table a Progress column with the progress of each job in the send state Sent.
- **FDS-JOB-13.2** While the active job of the device has the job name of the job, the UI shall show its status, good parts with nominal parts, and bad parts.
- **FDS-JOB-13.3** While the active job of the device has another job name, the UI shall show no progress for the job.
- **FDS-JOB-13.4** While the Jobs table shows a job in the send state Sent, the UI shall refresh the progress every 1 s.
- **FDS-JOB-13.5** If the progress cannot be read, then the UI shall show "Progress not available" for each job in the send state Sent.

### FDS-JOB-14 Job list requests of a machine · from URS-JOB-12
- **FDS-JOB-14.1** When a machine reports an event of type RequestCyclicJobListEventType, the JobService shall send it its jobs of the current day as FDS-JOB-11.4 to 11.16 state.
- **FDS-JOB-14.2** The JobService shall start to answer a request within 2 s after the EventService has kept its event record.
- **FDS-JOB-14.3** The JobService shall answer each request once, with one list for the requests of one machine that it reads together.
- **FDS-JOB-14.4** If the machine has no jobs on the current day, then the JobService shall send no list.
- **FDS-JOB-14.5** The JobService shall not answer requests that were kept before it started.
- **FDS-JOB-14.6** If the EventService cannot be reached, then the JobService shall log an error, keep trying, and answer the missed requests afterwards.
- **FDS-JOB-14.7** If a request cannot be answered because of an error, then the JobService shall log the error and not repeat the answer.

## Out of scope
- Enforcing roles — the product has no user accounts yet (URS Q-04).
- Job lists other than SendCyclicJobList (SendJobList, RequestJobListEventType) — not part of the EUROMAP 77 Jobs object.
- PlannedStart in the single send — SetCyclicJobData has no such input.
- StartJob, InterruptJob, FinishJob — later step (URS).
- Keeping the progress of a job after its machine runs another job — later step (URS).
- Events as job progress — later step (URS).
- Batches — later step (URS).
- Automatic sending — later step (URS).
- Recurring jobs — later step (URS).
- More than one material or product per job — owner brief J2.

## Open questions
Defaults from the owner brief 2026-12-24 are written as lines. @ivu confirms or changes them.
- **Q-01** @ivu — J1: does the JobService store the jobs, offer them to the UI, and send them to the device service of the device itself on the existing method call path (ADR-0002 amendment 16, ADR-0008)? Default: yes, no other service (FDS-JOB-05, 06.6).
- **Q-02** @ivu — J2: is the job content as listed, with the EUROMAP 77 job data (OPC 40077 v1.01 Jobs object, OPC 40083 v1.03 JobInformationType and CyclicJobInformationType)? Default: as in FDS-JOB-01.
- **Q-03** @ivu — J3: does each job have one planned day, and does the Jobs view show one day, today by default, with previous, next, and pick a day? Default: yes (FDS-JOB-01.1, 09).
- **Q-04** @ivu — J4: is sending a user action on one job, using SetCyclicJobData with 14 inputs in the given order, one-element arrays, and without starting the job? Default: yes (FDS-JOB-06).
- **Q-05** @ivu — J5: are create, change, delete, and send allowed in each send state, with a change keeping the send state, and may a job be sent again? Default: yes (FDS-JOB-03, 04, 06.8, 06.9).
- **Q-06** @ivu — J6: does the service wait up to 10 s for the device reply, and is everything except Good a Send failed with its reason? Default: yes (FDS-JOB-08).
- **Q-07** @ivu — J7: is a job sent only to a EUROMAP 77 device with a machine description holding at least one Interface, using the first Interface? Default: yes, otherwise Send failed (FDS-JOB-07).
- **Q-08** @ivu — URS Q-04: which role plans and sends jobs? Default: not enforced, as the product has no user accounts yet.
- **Q-09** @ivu — What shall the JobService answer when the ManagementService cannot be reached? Default: answer a server error, as for an unreachable broker today. Decide with the other failure cases.
- **Q-10** @ivu — In which time zone are the planned day and start time turned into the UTC PlannedStart? Default: the time zone of the host the JobService runs on.
- **Q-11** @ivu — Are JobClassification and JobPriority sent empty, PlannedProductionTime as 0, and LatestEnd as the OPC UA null DateTime in the job list? Default: yes (FDS-JOB-11.8 to 11.10).
- **Q-12** @ivu — Does SendCyclicJobList replace the job list on the machine, so that sending a day again replaces the earlier list? Default: yes, as the machine defines it, and the JobService sends the full day each time.
- **Q-13** @ivu — Does a machine without jobs on the current day get an empty list when it asks? Default: no, nothing is sent (FDS-JOB-14.4).
- **Q-14** @ivu — May two jobs of one machine have the same job name? The machine reports only the name, so both show the same progress. Default: yes, unchanged (FDS-JOB-13.2).

## Changelog
- 0.1.0 2026-12-24 @ivu — Initial draft from the owner brief of 2026-12-24 (J1 to J7).
- 0.2.0 2026-12-24 @ivu — Moved to the JobService and the Production UI (ADR-0008).
- 0.3.0 2026-12-24 @ivu — Planned start time (01.13, 02.9, 02.10, 05.7, 09.18, 09.19), Send day (FDS-JOB-11), Recipes (FDS-JOB-12), Q-10, Q-11.
- 0.4.0 2026-12-26 @ivu — Owner request 2026-12-26: job progress (13), job list requests of a machine (14), Q-13, Q-14.
