---
title: Production jobs
level: URS
area: JOB
status: Draft
owner: "@ivu"
version: 0.4.0
last_updated: 2026-12-27
---

# Production jobs — User Requirements

What Operators and Shift supervisors need to plan production jobs for machines and hand them over to the machines, building on the roles and terms of [system.urs.md](system.urs.md).

## Terms
- **Production job (job):** a planned production task for one machine on one planned day.
- **Planned day:** the calendar day for which a job is planned.
- **Sending a job:** handing a job over to its machine through the machine's standard MES interface.

## Requirements

### Planning jobs
- **URS-JOB-01** The Shift supervisor shall be able to create a job for a machine on a planned day.
- **URS-JOB-02** The Shift supervisor shall be able to change a job.
- **URS-JOB-03** The Shift supervisor shall be able to delete a job.
- **URS-JOB-04** The Operator shall be able to view a job.
- **URS-JOB-05** The Operator shall be able to view the jobs of a chosen planned day.
- **URS-JOB-08** The Shift supervisor shall be able to plan the start time of a job on its planned day.
- **URS-JOB-10** The Shift supervisor shall be able to choose a recipe stored on the machine for a job.

### Sending jobs
- **URS-JOB-06** The Shift supervisor shall be able to send a job to its machine.
- **URS-JOB-07** The Operator shall be able to see whether sending a job succeeded.
- **URS-JOB-09** The Shift supervisor shall be able to send all jobs of a planned day to their machines, each machine getting its jobs as one list in start-time order.
- **URS-JOB-12** When a machine asks for its jobs, the system shall send it its jobs of the current day.

### Following jobs
- **URS-JOB-11** The Operator shall be able to see the progress of a sent job as its machine reports it.

### Running jobs one after another
- **URS-JOB-13** The Operator shall be able to let a machine run its jobs of the current day automatically, one after another in start-time order.
- **URS-JOB-14** When a job needs another mould or recipe than the machine has active, the system shall wait for the Operator before it starts the job.
- **URS-JOB-15** If a job is interrupted or cannot be started, then the system shall start no further job on that machine and show the reason.
- **URS-JOB-16** The Operator shall be able to see which jobs of a day are running and which are finished.

## Out of scope
- Keeping the progress of a job after its machine runs another job — later step.
- Events as job progress — later step.
- Relation of jobs to batches, and recipes kept outside the machine — later step.
- Starting, interrupting, or finishing a single job remotely — covered by [moulding.urs.md](moulding.urs.md).
- Continuing with the jobs of the next day — owner decision 2026-12-27.
- Automatic sending at a planned time — later step.
- Recurring jobs — later step.

## Open questions
- **Q-01** @ivu — Does "running per day" mean one planned day per job, or a job that recurs every day? Default: one planned day per job.
- **Q-02** @ivu — Is a job sent by the user, or automatically at a planned time? Default: by the user.
- **Q-03** @ivu — Does sending also start the job on the machine? Default: no, the job is only handed over, and the machine operator starts it.
- **Q-04** @ivu — Which role plans and sends jobs, and which role only views them? Default: Shift supervisor plans and sends, Operator views and sees the result.
- **Q-05** @ivu — May a job be changed or deleted after it was sent? Default: yes, in any state, and a changed job can be sent again (owner brief 2026-12-24, J5).
- **Q-06** @ivu — What does a job contain? Default: machine, planned day, and a name, with the machine-specific content decided at FDS level.

## Changelog
- 0.1.0 2026-12-24 @ivu — Initial draft.
- 0.2.0 2026-12-24 @ivu — Owner decisions: planned start time (08), send the day's jobs as one list per machine in start-time order (09), recipe picker from the machine (10).
- 0.3.0 2026-12-26 @ivu — Owner request 2026-12-26: job progress (11), answering a machine that asks for its jobs (12).
- 0.4.0 2026-12-27 @ivu — Owner decision 2026-12-27: running the jobs of a day one after another (13 to 16).
