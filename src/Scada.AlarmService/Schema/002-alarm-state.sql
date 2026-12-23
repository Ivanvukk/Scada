-- SDS-ALM-15, SDS-ALM-16 — Alarm state per alarm with its latest handled record
CREATE TABLE IF NOT EXISTS alarm_state (
    device_id uuid NOT NULL,
    condition_id text NOT NULL,
    active boolean NOT NULL,
    severity smallint NOT NULL,
    message text,
    event_id text NOT NULL,
    device_time timestamptz NOT NULL,
    tx_id xid8 NOT NULL,
    sequence bigint NOT NULL,
    CONSTRAINT alarm_state_pkey PRIMARY KEY (device_id, condition_id)
);

-- SDS-ALM-17 — One-row checkpoint of the last handled record
CREATE TABLE IF NOT EXISTS alarm_checkpoint (
    id boolean NOT NULL DEFAULT true,
    tx_id xid8 NOT NULL,
    sequence bigint NOT NULL,
    CONSTRAINT alarm_checkpoint_pkey PRIMARY KEY (id),
    CONSTRAINT alarm_checkpoint_one_row CHECK (id)
);

-- SDS-ALM-17 — Initially (0, 0)
INSERT INTO alarm_checkpoint (tx_id, sequence) VALUES ('0', 0) ON CONFLICT DO NOTHING;
