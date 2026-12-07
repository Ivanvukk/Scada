-- Runs once, when the postgres volume is first created.
-- scada:         configuration (tags, alarms, devices) - owned by ManagementService
-- scada_history: tag history (TimescaleDB hypertables) - owned by HistorianService

CREATE DATABASE scada_history;

\connect scada_history
CREATE EXTENSION IF NOT EXISTS timescaledb;
