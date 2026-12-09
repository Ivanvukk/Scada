---
standard: ANSI/ISA-18.2 — Management of Alarm Systems for the Process Industries
equivalent: IEC 62682 — Management of alarm systems for the process industries
status: Selected — first target
owner: "@ivu"
last_updated: 2026-12-09
---

# ISA-18.2 / IEC 62682 — Alarm management

## Summary
ISA-18.2 defines how to design, run, and maintain an alarm system so that every alarm is meaningful to the operator, needs an action, and arrives at a rate the operator can handle. IEC 62682 is the international standard based on it, with essentially the same content. The standard covers the **whole lifecycle** of alarms, from a written alarm philosophy, through rationalization of each alarm, to monitoring alarm performance with KPIs. Part of it is about **work processes** (philosophy, rationalization, management of change), and part is about **system capabilities**, which the software must provide. Only the second part is our product's job, but the product must support the first.

## Key terms
- **Alarm:** an audible and/or visible means of telling the operator about an equipment malfunction, process deviation, or abnormal condition that **requires a response**. A notification that needs no operator action is not an alarm.
- **Alarm philosophy:** the site's document that defines how alarms are designed, prioritized, and managed.
- **Rationalization:** reviewing each alarm against the philosophy: is it needed, what is its cause, consequence, operator action, priority, and limit?
- **Master alarm database:** the authorized list of alarms and their attributes, with the rationalization results.
- **Shelving:** an operator temporarily suppresses an alarm, under control and with a time limit.
- **Suppressed by design:** the system suppresses an alarm automatically based on process state, e.g. when equipment is stopped.
- **Out of service:** an alarm removed from service, e.g. for maintenance, under an authorized procedure.
- **Nuisance alarms:** chattering (repeatedly turning on and off), fleeting (very short), and stale (active for a long time) alarms.
- **Alarm flood:** more alarms than an operator can handle, e.g. more than 10 in 10 minutes.

## Lifecycle
1. **Philosophy:** write the alarm philosophy.
2. **Identification:** collect potential alarms (from hazard studies, operations, and incidents).
3. **Rationalization:** justify, prioritize, and document each alarm.
4. **Detailed design:** set the limits, deadbands, delays, and HMI presentation.
5. **Implementation:** build, test, and train.
6. **Operation:** respond to alarms, with shelving as a controlled tool.
7. **Maintenance:** out-of-service handling and testing.
8. **Monitoring and assessment:** measure KPIs and find bad actors.
9. **Management of change:** every alarm change is authorized and recorded.
10. **Audit:** periodic review of the alarm system and work processes.

## Typical performance targets
These are commonly used values from the standard and from EEMUA 191 guidance. Check them against the current edition.
| KPI | Target |
|---|---|
| Average alarm rate per operator | ~6 per hour (1 per 10 min) "very likely acceptable" · ~12 per hour "maximum manageable" |
| Time in alarm flood (> 10 alarms / 10 min) | < ~1 % of the time |
| Peak alarms in 10 min | ≤ 10 |
| Stale alarms (active > 24 h) | < 5 at any time |
| Chattering and fleeting alarms | 0, fixed on detection |
| Priority distribution (low / medium / high) | ~80 % / ~15 % / ~5 % |

## Capabilities the software must provide
These are the parts that turn into requirements for our AlarmService and HMI:
- **Alarm attributes:** priority, limit, deadband, on-delay and off-delay, class, cause, consequence, operator action, and the response time allowed.
- **Alarm states:** normal, unacknowledged, acknowledged, returned to normal but unacknowledged, latched, shelved, suppressed by design, and out of service. State changes are timestamped.
- **Nuisance-alarm handling:** deadband and on/off delays per alarm, and detection of chattering and fleeting alarms.
- **Shelving:** by authorized roles only, always with a time limit, visible in a shelved-alarms list, and logged.
- **Suppression by design:** state-based suppression, visible to the operator, and logged.
- **Out-of-service handling:** authorized, visible, and logged.
- **Alarm and event journal:** every alarm state change and operator action, kept for analysis.
- **Alarm presentation:** distinct by priority, with sorting and filtering, and the alarm summary display. (This overlaps with ISA-101.)
- **Performance monitoring:** KPI reports (alarm rates, floods, top 10 bad actors, stale, chattering, priority distribution).
- **Management of change:** alarm configuration changes are authorized and recorded in the audit trail, and the master alarm database can be exported.

## Relevance for our system
- **AlarmService** (`.doc/Services.md`): owns alarm evaluation, the alarm list, and alarm events. Most capabilities above land there.
- **ManagementService:** alarm configuration, i.e. the master alarm database and management of change.
- **HistorianService:** the alarm and event journal, and the KPI data.
- **Frontend:** alarm presentation, acknowledging, and shelving.
- **System URS:** the alarm-rate default (≤ 6 alarms per operator per hour) already matches the standard's "acceptable" rate.

## What compliance would mean for us
- The product **supports** the lifecycle. Writing the alarm philosophy and doing rationalization are the customer's or site's work, but our tools must make them possible: the master alarm database, its attributes, and change records.
- Every software capability listed above is covered by URS and FDS requirements, and verified by tests.

## Next steps
1. An alarm-management URS (`docs/requirements/alarm-management.urs.md`) derived from the capabilities above, using the roles from `system.urs.md`.
2. Decide which capabilities are in version 1. For example, KPI reporting could come later.
