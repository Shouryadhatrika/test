-- Adds fields the React frontend expects on each vehicle record.
-- Safe to run multiple times.

ALTER TABLE vehicles ADD COLUMN IF NOT EXISTS driver_name VARCHAR(100);
ALTER TABLE vehicles ADD COLUMN IF NOT EXISTS contact_number VARCHAR(20);

-- Optional: backfill placeholders so the UI isn't blank until real data is entered.
-- UPDATE vehicles SET driver_name = 'Unassigned' WHERE driver_name IS NULL;
