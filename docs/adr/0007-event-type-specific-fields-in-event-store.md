# ADR-0007: Event-type-specific fields in the event store

- **Status:** Accepted
- **Date:** 2026-12-23
- **Decided by:** @ivu
- **Applies to:** the EventService, `Scada.EventStore`, and every device service that writes event records (first: `Scada.OpcUaDeviceService`).
- **Amends:** [ADR-0004](0004-event-store-and-event-sourced-alarms.md), section 2.2 (columns of `events`).

## Context

The columns of `events` hold only the fields every event has (ADR-0004, section 2.2, and ADR-0005). Some event types carry more fields. EUROMAP 77 defines the classification of a message condition, the help text of a help alarm, and the status and input node of a monitored parameter alarm. Machine makers also add their own fields to cycle parameters events.

The owner wants these fields delivered (owner decision 2026-12-23, FDS-EMAP-05.5, 05.6, 06.4, 06.5, 06.6). Today they have no place in the event store.

## Decision

1. Table `events` gets one more column: `fields`: `jsonb`, `null` allowed, no default.
2. `fields` is a JSON object. Each member holds one event-type-specific field: the member name is the field name and the member value is the field value.
3. A writer sets `fields` to `null` when the event has no event-type-specific fields.
4. The column is added to the existing create script of `events`, not by a migration. Nothing is deployed yet. A development database created before this change must be recreated.
5. Reading `fields` through the EventService API and showing it in the UI are not part of this decision.
6. All other parts of ADR-0004 and ADR-0005 stay as they are. `alarm_events` in the alarm database is unchanged.

## Alternatives considered

- **One typed column per known field.** Rejected: maker-specific cycle parameter fields are not known in advance, so they would need a generic column anyway.
- **Append the fields to `message`.** Rejected: the fields could not be queried, and the message text would become harder to read.

## Consequences

- **Positive:** one column holds any number of event-type-specific fields, for every companion profile, with no schema change per field.
- **Negative:** the `events` contract changes, so every writer and `EventRecord` change with it. Development databases created before this change must be recreated. The content of `fields` is not checked by the database.
- **Neutral:** writers of events without extra fields only pass `null`.

## Follow-up

- Update the event history FDS and SDS (EventService, `Scada.EventStore`) and the device service FDS and SDS (companion-interfaces, euromap77).
- Change `001-events.sql`, `EventRecord`, `NpgsqlEventStoreWriter`, and the device service writers, with tests.
