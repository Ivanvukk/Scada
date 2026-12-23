---
title: Production jobs
level: URS
area: JOB
status: Draft
owner: "@ivu"
version: 0.1.0
last_updated: 2026-12-24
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

### Sending jobs
- **URS-JOB-06** The Shift supervisor shall be able to send a job to its machine.
- **URS-JOB-07** The Operator shall be able to see whether sending a job succeeded.

## Out of scope
- Feedback from the machine on a job, such as status and counters — later step.
- Events as job progress — later step.
- Relation of jobs to recipes and to batches — later step.
- Starting, interrupting, or finishing a job remotely — later step.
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
