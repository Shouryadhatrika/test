# GPS Fleet Tracking Platform
### ASP.NET Core 8 MVC + Web API | FMB920 | SignalR | PostgreSQL + TimescaleDB | Redis

---

## Architecture

```
FMB920 Device (TCP :5027)
        │  Codec 8 / 8E binary
        ▼
TcpDeviceServer.cs  (BackgroundService)
        │  Parsed AvlRecord
        ▼
LocationService.cs
        ├── PostgreSQL + TimescaleDB  (location_history)
        ├── live_locations table      (latest ping upsert)
        ├── Redis cache               (live:{vehicleId})
        └── SignalR TrackingHub       (push to frontend)
                │
                ▼
ASP.NET Core API (:5000)
        ├── /api/auth/login           → JWT token
        ├── /api/vehicles             → fleet list
        ├── /api/live                 → live positions
        ├── /api/history              → route playback
        ├── /api/reports/*            → 10 report types
        └── MVC Views (Razor)         → all portal pages
```

---

## Project Structure

```
GpsTracking/
├── config/
│   └── schema.sql          DB schema + seed data
├── Controllers/
│   ├── AuthController.cs   POST /api/auth/login
│   ├── VehicleController.cs
│   ├── LiveController.cs
│   ├── ReportsController.cs
│   └── DashboardController.cs  (MVC page routes)
├── Hubs/
│   └── TrackingHub.cs      SignalR hub
├── Models/
│   └── Models.cs           All domain + DTO models
├── Services/
│   └── LocationService.cs  Core location processing
├── TCP/
│   ├── Codec8Parser.cs     Binary packet decoder
│   └── TcpDeviceServer.cs  BackgroundService
├── Views/
│   ├── Account/Login.cshtml
│   ├── Dashboard/Index.cshtml
│   ├── Maps/LiveStatus.cshtml
│   ├── Maps/LiveTracking.cshtml
│   ├── Maps/History.cshtml
│   ├── QuickView/Index.cshtml
│   ├── ReportView/          (10 report pages)
│   └── Shared/_Layout.cshtml
├── wwwroot/
│   ├── css/app.css
│   └── js/app.js + report-*.js
├── appsettings.json
└── Program.cs
```

---

## Setup Guide

### 1. Prerequisites
```bash
# Ubuntu 22.04
sudo apt install postgresql-15 redis-server dotnet-sdk-8.0

# TimescaleDB
sudo apt install timescaledb-postgresql-15
sudo timescaledb-tune --quiet --yes
sudo systemctl restart postgresql
```

### 2. Database
```bash
sudo -u postgres psql << 'SQL'
CREATE DATABASE gps_tracking;
CREATE USER gps_user WITH PASSWORD 'yourpassword';
GRANT ALL PRIVILEGES ON DATABASE gps_tracking TO gps_user;
\c gps_tracking
CREATE EXTENSION timescaledb;
SQL

psql -U gps_user -d gps_tracking -f config/schema.sql
```

### 3. Configure appsettings.json
```json
{
  "ConnectionStrings": {
    "Postgres": "Host=localhost;Port=5432;Database=gps_tracking;Username=gps_user;Password=yourpassword",
    "Redis":    "localhost:6379"
  },
  "Jwt": {
    "Secret":      "YOUR_32_CHAR_MINIMUM_SECRET_KEY_HERE",
    "Issuer":      "GpsTracking",
    "Audience":    "GpsTracking",
    "ExpiresHours": 8
  },
  "GoogleMaps": {
    "ApiKey": "YOUR_RESTRICTED_GOOGLE_MAPS_KEY"
  },
  "Tcp": {
    "Port":            5027,
    "DeviceTimeoutMs": 120000
  }
}
```

### 4. Run
```bash
cd GpsTracking
dotnet restore
dotnet run
# App starts on http://localhost:5000
# TCP server on port 5027
```

### 5. Add your 200 vehicles
```sql
-- Add each FMB920 with its IMEI
INSERT INTO vehicles (vehicle_no, imei, ps_id, vehicle_type)
VALUES ('TG09P0590', '353201354766344', 3, 'Patrol');
```

### 6. Configure FMB920 devices
In Teltonika Configurator:
```
GPRS → Server Settings
  Server IP/Domain : your-server-ip
  Server Port      : 5027
  Protocol         : TCP
  APN              : your-sim-apn
```

---

## API Endpoints

| Method | Route | Auth | Description |
|--------|-------|------|-------------|
| POST | /api/auth/login | ❌ | Login → JWT |
| GET  | /api/auth/me | ✅ | Current user |
| GET  | /api/vehicles | ✅ | All vehicles + status |
| GET  | /api/vehicles/status-count | ✅ | Dashboard counts |
| GET  | /api/vehicles/{id} | ✅ | Single vehicle |
| GET  | /api/zones | ✅ | Zone list |
| GET  | /api/police-stations | ✅ | PS list |
| GET  | /api/live | ✅ | All live positions |
| GET  | /api/live/{id} | ✅ | Single vehicle live |
| GET  | /api/history | ✅ | Route history |
| GET  | /api/reports/speed | ✅ | Speed report |
| GET  | /api/reports/stoppage | ✅ | Stoppage report |
| GET  | /api/reports/idle | ✅ | Idle report |
| GET  | /api/reports/distance | ✅ | Distance report |
| GET  | /api/reports/geofence | ✅ | Geofence alerts |
| GET  | /api/reports/movement-detail | ✅ | Movement detail |
| GET  | /api/reports/events | ✅ | Event details |
| GET  | /api/reports/day-summary | ✅ | Hourly breakdown |
| GET  | /api/reports/month-summary | ✅ | Daily breakdown |
| GET  | /api/reports/performance | ✅ | KPI summary |
| GET  | /api/maps/key | ✅ | Google Maps key (server-side) |

Swagger UI: http://localhost:5000/swagger

## SignalR Events

Connect: `ws://your-server/trackinghub`

| Event (server→client) | Payload |
|----------------------|---------|
| `LocationUpdate` | `{ vehicleId, vehicleNo, latitude, longitude, speed, status, ... }` |
| `Alert` | `{ vehicleNo, alertType, message, latitude, longitude }` |

| Event (client→server) | |
|----------------------|--|
| `SubscribeVehicle(vehicleId)` | Subscribe to one vehicle |

---

## Security

- Google Maps API key is **never exposed in HTML** — fetched via authenticated `/api/maps/key`
- JWT required for all API endpoints and pages
- Unknown FMB920 IMEIs rejected at TCP handshake
- Rate limiting on login endpoint
- Passwords stored as bcrypt hashes

---

## Default Login
```
Username: admin
Password: Admin@123
```
**Change immediately after first login.**
