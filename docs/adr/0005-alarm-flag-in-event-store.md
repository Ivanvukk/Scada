# ADR-0005: Alarm flag in the event store

- **Status:** Accepted
- **Date:** 2026-12-23
- **Decided by:** @ivu
- **Applies to:** the EventService, `Scada.EventStore`, and every device service that writes event records (first: `Scada.OpcUaDeviceService`).
- **Amends:** [ADR-0004](0004-event-store-and-event-sourced-alarms.md), section 2.2 (columns of `events`).

## Context

A device service writes each alarm change into the alarm database and into the event store (ADR-0004, sections 4.2 and 4.3). Event history therefore holds alarm changes and plain events side by side.

Today a reader of `events` can only tell them apart by two different rules: a device alarm has `condition_id` set, and a system alarm has `kind` `1`. The second rule holds only because nothing else is written with `kind` `1` yet.

The owner wants alarms and plain events clearly separated in the event store (owner decision 2026-12-23).

## Decision

1. Table `events` gets one more column: `is_alarm`: `boolean`, `not null`, no default. It is `true` for an alarm change and `false` for every other event.
2. An alarm change is each condition a device reports and each system alarm a device service raises (ADR-0004, section 4.3).
3. Every writer sets `is_alarm` on every event record. A writer that leaves it out fails at insert instead of storing a wrong value.
4. The column is added to the existing create script of `events`, not by a migration. Nothing is deployed yet. A development database created before this change must be recreated.
5. All other parts of ADR-0004 stay as they are, including the meaning of `kind` and `condition_id`.

## Alternatives considered

- **Keep the two rules (`condition_id`, `kind`).** Rejected: two rules for one question, and the `kind` rule breaks as soon as a device service writes a system event that is not an alarm.
- **Set `condition_id` on system alarm events too, and use "`condition_id` is set" as the one rule.** Rejected by the owner: the meaning is implicit, and an explicit column is clearer to anyone who reads the table.
- **Stop writing alarm changes into `events`.** Rejected: it breaks URS-EVT-03 (an event record of each alarm change), and event history would no longer be one timeline of a device.
- **Add the column with a migration script.** Rejected for now: no database is deployed, so an in-place change is simpler.

## Consequences

- **Positive:** one explicit, queryable rule tells alarms from plain events in the event store.
- **Negative:** the `events` contract changes, so every writer and `EventRecord` change with it. Development databases created before this change must be recreated.
- **Neutral:** `alarm_events` in the alarm database is unchanged. It holds only alarms already.

## Follow-up

- Update the event history FDS and SDS (EventService, `Scada.EventStore`) and the device service FDS and SDS (companion-interfaces, opc-ua-device).
- Change `001-events.sql`, `EventRecord`, `NpgsqlEventStoreWriter`, and the device service writers, with tests.
