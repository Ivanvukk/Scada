-- SDS-EVT-05 — Table events, range-partitioned by month on device_time, columns of ADR-0004 section 2.2
-- SDS-EVT-09 — No foreign key to any Device configuration table
-- SDS-EVT-18 — No DEFAULT partition is created
CREATE TABLE IF NOT EXISTS events (
    -- SDS-EVT-07 — Database orders records by insert
    sequence bigint GENERATED ALWAYS AS IDENTITY,
    -- SDS-EVT-41 — NOT NULL except message, source_name, condition_id, fields
    device_id uuid NOT NULL,
    kind smallint NOT NULL,
    event_id text NOT NULL,
    event_type text NOT NULL,
    event_type_name text NOT NULL,
    device_time timestamptz NOT NULL,
    -- SDS-EVT-06 — Database sets the time of receipt
    recorded_time timestamptz NOT NULL DEFAULT now(),
    severity smallint NOT NULL,
    message text,
    source_name text,
    condition_id text,
    -- SDS-EVT-44 — Alarm flag, NOT NULL without a default
    is_alarm boolean NOT NULL,
    -- SDS-EVT-60 — Event-type-specific fields, nullable without a default
    fields jsonb,
    -- SDS-EVT-10 — Severity between 1 and 1000, no check on kind
    CONSTRAINT events_severity_check CHECK (severity BETWEEN 1 AND 1000),
    -- SDS-EVT-08 — Unique key including the partition key
    CONSTRAINT events_device_id_event_id_device_time_key UNIQUE (device_id, event_id, device_time)
) PARTITION BY RANGE (device_time);

-- SDS-EVT-11 — NOLOGIN group role events_writer
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'events_writer') THEN
        CREATE ROLE events_writer NOLOGIN;
    END IF;
END
$$;

-- SDS-EVT-12 — events_writer may only insert into events
GRANT INSERT ON events TO events_writer;

-- SDS-EVT-57 — Index for the latest records, newest first
CREATE INDEX IF NOT EXISTS events_device_time_sequence_idx ON events (device_time DESC, sequence DESC);
-- SDS-EVT-67 — Indexes for the latest records of one device or event type
CREATE INDEX IF NOT EXISTS events_device_id_device_time_sequence_idx ON events (device_id, device_time DESC, sequence DESC);
CREATE INDEX IF NOT EXISTS events_event_type_name_device_time_sequence_idx ON events (event_type_name, device_time DESC, sequence DESC);
