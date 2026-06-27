-- ============================================================
-- GPS Fleet Tracking — Database Schema
-- PostgreSQL 15 + TimescaleDB
-- ============================================================

CREATE EXTENSION IF NOT EXISTS timescaledb;

-- Zones
CREATE TABLE zones (
    id        SERIAL PRIMARY KEY,
    zone_name VARCHAR(100) NOT NULL,
    created_at TIMESTAMPTZ DEFAULT NOW()
);

-- Police Stations
CREATE TABLE police_stations (
    id       SERIAL PRIMARY KEY,
    zone_id  INT REFERENCES zones(id),
    ps_name  VARCHAR(150) NOT NULL,
    created_at TIMESTAMPTZ DEFAULT NOW()
);

-- Vehicles
CREATE TABLE vehicles (
    id           SERIAL PRIMARY KEY,
    vehicle_no   VARCHAR(20) UNIQUE NOT NULL,
    imei         VARCHAR(20) UNIQUE,
    ps_id        INT REFERENCES police_stations(id),
    vehicle_type VARCHAR(50) DEFAULT 'Patrol',
    is_active    BOOLEAN DEFAULT TRUE,
    created_at   TIMESTAMPTZ DEFAULT NOW()
);

-- Live Locations (latest ping per vehicle)
CREATE TABLE live_locations (
    vehicle_id    INT PRIMARY KEY REFERENCES vehicles(id),
    latitude      DOUBLE PRECISION NOT NULL,
    longitude     DOUBLE PRECISION NOT NULL,
    speed         FLOAT DEFAULT 0,
    heading       FLOAT DEFAULT 0,
    ignition      BOOLEAN DEFAULT FALSE,
    status        VARCHAR(20) DEFAULT 'NoSignal',
    location_name TEXT,
    updated_at    TIMESTAMPTZ DEFAULT NOW()
);

-- Location History (TimescaleDB time-series)
CREATE TABLE location_history (
    time            TIMESTAMPTZ NOT NULL,
    vehicle_id      INT NOT NULL REFERENCES vehicles(id),
    latitude        DOUBLE PRECISION NOT NULL,
    longitude       DOUBLE PRECISION NOT NULL,
    speed           FLOAT DEFAULT 0,
    heading         FLOAT DEFAULT 0,
    ignition        BOOLEAN DEFAULT FALSE,
    satellites      INT DEFAULT 0,
    gsm_signal      INT DEFAULT 0,
    battery_voltage FLOAT,
    event_id        INT DEFAULT 0
);

-- Convert to TimescaleDB hypertable
SELECT create_hypertable('location_history', 'time');
CREATE INDEX ON location_history (vehicle_id, time DESC);

-- Alerts
CREATE TABLE alerts (
    id         SERIAL PRIMARY KEY,
    vehicle_id INT REFERENCES vehicles(id),
    alert_type VARCHAR(50) NOT NULL,
    message    TEXT,
    latitude   DOUBLE PRECISION,
    longitude  DOUBLE PRECISION,
    is_read    BOOLEAN DEFAULT FALSE,
    created_at TIMESTAMPTZ DEFAULT NOW()
);

-- Geofences
CREATE TABLE geofences (
    id         SERIAL PRIMARY KEY,
    name       VARCHAR(100) NOT NULL,
    center_lat DOUBLE PRECISION NOT NULL,
    center_lng DOUBLE PRECISION NOT NULL,
    radius_m   INT DEFAULT 500,
    is_active  BOOLEAN DEFAULT TRUE,
    created_at TIMESTAMPTZ DEFAULT NOW()
);

-- Users
CREATE TABLE users (
    id            SERIAL PRIMARY KEY,
    username      VARCHAR(50) UNIQUE NOT NULL,
    password_hash TEXT NOT NULL,
    role          VARCHAR(20) DEFAULT 'viewer',
    ps_id         INT REFERENCES police_stations(id),
    last_login    TIMESTAMPTZ,
    is_active     BOOLEAN DEFAULT TRUE,
    created_at    TIMESTAMPTZ DEFAULT NOW()
);

-- ── Seed Data ─────────────────────────────────────────────────

INSERT INTO zones (zone_name) VALUES
('ACP Traffic Khairatabad Zone'),
('ACP Traffic Secunderabad Zone'),
('ACP Traffic Jubilee Hills Zone'),
('ACP Traffic Golkonda Zone'),
('ACP Traffic Rajendranagar Zone'),
('ACP Traffic Chandrayangutta Zone'),
('ACP Traffic Charminar Zone'),
('ACP Traffic Shamshabad Zone');

INSERT INTO police_stations (zone_id, ps_name) VALUES
(1,'Abids TrafficPs'),(1,'Kachiguda TrafficPs'),(1,'Saifabad TrafficPs'),
(1,'Mahankali TrafficPs'),(1,'Sultanbazar TrafficPs'),
(2,'Secunderabad TrafficPs'),(2,'Chilkalguda TrafficPs'),(2,'SR Nagar TrafficPs'),
(3,'Jubilee Hills TrafficPs'),(3,'Banjarah Hills TrafficPs'),(3,'Panjagutta TrafficPs'),
(4,'Golkonda TrafficPs'),(5,'Rajendranagar TrafficPs'),
(6,'Chandrayangutta TrafficPs'),(7,'Charminar TrafficPs'),(7,'Mirchowk TrafficPs'),
(7,'Falaknuma TrafficPs'),(8,'Shamshabad TrafficPs');

-- Default admin user (password: Admin@123)
-- bcrypt hash of "Admin@123" with cost 10
INSERT INTO users (username, password_hash, role)
VALUES ('admin', '$2b$10$X9mNxJ8gPqR3kL5wV7yZ2OeA4cF6hT1nM0pD3sG8jK2qL7bN9vE4u', 'admin');

-- Sample vehicles (update IMEIs to match your FMB920 devices)
INSERT INTO vehicles (vehicle_no, imei, ps_id, vehicle_type) VALUES
('TG09P0001', '353201354766001', 1, 'Patrol'),
('TG09P0002', '353201354766002', 1, 'Patrol'),
('TG09P0003', '353201354766003', 2, 'Patrol'),
('TG09P0004', '353201354766004', 2, 'Patrol'),
('TG09P0005', '353201354766005', 3, 'Patrol');
