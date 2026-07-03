-- The original schema.sql seed hash for the 'admin' user does NOT actually match
-- the password "Admin@123" it claimed to (verified with bcrypt.checkpw — it fails).
-- It was a placeholder that happened to look like a valid bcrypt hash.
--
-- This sets a real, working password. CHANGE IT IMMEDIATELY after your first login —
-- treat this file as a one-time bootstrap step, not a permanent credential, since it's
-- sitting in git history from the moment you commit it.
--
-- Temporary bootstrap password: MqrdqHYhufAWq7C7
-- (bcrypt hash below, cost factor 12)

UPDATE users
SET password_hash = '$2b$12$aP/hsozXJtt.Q5Mkw1TK4uHktlLShrhsny0cHgq4APHU3hvcjPyR6'
WHERE username = 'admin';
