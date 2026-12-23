-- SDS-ALM-06 — Table alarm_events, range-partitioned by month on device_time, columns of events plus active
-- SDS-ALM-11 — No foreign key to any Device configuration table
-- SDS-ALM-12 — No DEFAULT partition is created
CREATE TABLE IF NOT EXISTS alarm_events (
    -- SDS-ALM-09 — Database orders records by insert
    sequence bigint GENERATED ALWAYS AS IDENTITY,
    device_id uuid NOT NULL,
    kind smallint NOT NULL,
    event_id text NOT NULL,
    event_type text NOT NULL,
    event_type_name text NOT NULL,
    device_time timestamptz NOT NULL,
    -- SDS-ALM-08 — Database sets the time of receipt
    recorded_time timestamptz NOT NULL DEFAULT now(),
    severity smallint NOT NULL,
    message text,
    source_name text,
    -- SDS-ALM-07 — Condition id identifies the alarm
    condition_id text NOT NULL,
    active boolean NOT NULL,
    -- SDS-ALM-13 — Transaction that inserted the row
    tx_id xid8 NOT NULL DEFAULT pg_current_xact_id(),
    -- SDS-ALM-10 — Unique key including the partition key
    CONSTRAINT alarm_events_device_id_event_id_device_time_key UNIQUE (device_id, event_id, device_time)
) PARTITION BY RANGE (device_time);

-- SDS-ALM-14 — Index for the projector query
CREATE INDEX IF NOT EXISTS alarm_events_tx_id_sequence_idx ON alarm_events (tx_id, sequence);

-- SDS-ALM-18 — NOLOGIN group role alarms_writer
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'alarms_writer') THEN
        CREATE ROLE alarms_writer NOLOGIN;
    END IF;
END
$$;

-- SDS-ALM-19 — alarms_writer may only insert into alarm_events
GRANT INSERT ON alarm_events TO alarms_writer;
