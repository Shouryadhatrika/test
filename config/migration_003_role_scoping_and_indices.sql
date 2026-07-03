-- Adds zone-level scoping for roles like ACP that oversee a whole zone
-- rather than a single station (ps_id already covers station-level roles like SHO).
-- JC/DCP are expected to have both NULL, meaning citywide access.
-- Safe to run multiple times.

ALTER TABLE users ADD COLUMN IF NOT EXISTS zone_id INT REFERENCES zones(id);

-- Indices to keep report queries fast as location_history grows.
CREATE INDEX IF NOT EXISTS idx_location_history_vehicle_time
    ON location_history (vehicle_id, time);

CREATE INDEX IF NOT EXISTS idx_alerts_vehicle_created
    ON alerts (vehicle_id, created_at);

CREATE INDEX IF NOT EXISTS idx_vehicles_ps_id ON vehicles (ps_id);
CREATE INDEX IF NOT EXISTS idx_police_stations_zone_id ON police_stations (zone_id);
