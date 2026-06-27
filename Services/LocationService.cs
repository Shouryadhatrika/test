using Dapper;
using GpsTracking.Data;
using GpsTracking.Hubs;
using GpsTracking.Models;
using GpsTracking.TCP;
using Microsoft.AspNetCore.SignalR;
using StackExchange.Redis;
using System.Text.Json;

namespace GpsTracking.Services;

public class LocationService
{
    private readonly DbService _db;
    private readonly IDatabase _redis;
    private readonly IHubContext<TrackingHub> _hub;
    private readonly ILogger<LocationService> _logger;

    // In-memory IMEI → Vehicle cache
    private static readonly Dictionary<string, Vehicle> _imeiCache = new();
    private static readonly SemaphoreSlim _cacheLock = new(1, 1);

    public LocationService(DbService db, IConnectionMultiplexer redis,
        IHubContext<TrackingHub> hub, ILogger<LocationService> logger)
    {
        _db     = db;
        _redis  = redis.GetDatabase();
        _hub    = hub;
        _logger = logger;
    }

    public async Task<Vehicle?> GetVehicleByImeiAsync(string imei)
    {
        await _cacheLock.WaitAsync();
        try
        {
            if (_imeiCache.TryGetValue(imei, out var cached)) return cached;

            using var conn = _db.Open();
            var v = await conn.QueryFirstOrDefaultAsync<Vehicle>(
                @"SELECT v.id, v.vehicle_no, v.vehicle_type, v.imei, v.ps_id,
                         ps.ps_name, z.zone_name
                  FROM vehicles v
                  LEFT JOIN police_stations ps ON v.ps_id = ps.id
                  LEFT JOIN zones z ON ps.zone_id = z.id
                  WHERE v.imei = @Imei AND v.is_active = TRUE",
                new { Imei = imei });

            if (v != null) _imeiCache[imei] = v;
            return v;
        }
        finally { _cacheLock.Release(); }
    }

    public async Task HandleUpdateAsync(string imei, AvlRecord rec)
    {
        try
        {
            var vehicle = await GetVehicleByImeiAsync(imei);
            if (vehicle == null) return;

            // Skip 0,0 coordinates
            if (rec.Latitude == 0 && rec.Longitude == 0) return;

            using var conn = _db.Open();

            // 1. Upsert live_locations
            await conn.ExecuteAsync(
                @"INSERT INTO live_locations
                  (vehicle_id, latitude, longitude, speed, heading, ignition, status, updated_at)
                  VALUES (@VehicleId,@Lat,@Lng,@Speed,@Heading,@Ignition,@Status,@Time)
                  ON CONFLICT (vehicle_id) DO UPDATE SET
                    latitude=EXCLUDED.latitude, longitude=EXCLUDED.longitude,
                    speed=EXCLUDED.speed, heading=EXCLUDED.heading,
                    ignition=EXCLUDED.ignition, status=EXCLUDED.status,
                    updated_at=EXCLUDED.updated_at",
                new { VehicleId = vehicle.Id, Lat = rec.Latitude, Lng = rec.Longitude,
                      Speed = rec.Speed, Heading = rec.Heading, Ignition = rec.Ignition,
                      Status = rec.Status, Time = rec.Timestamp });

            // 2. Insert into location_history (TimescaleDB)
            await conn.ExecuteAsync(
                @"INSERT INTO location_history
                  (time, vehicle_id, latitude, longitude, speed, heading,
                   ignition, satellites, gsm_signal, battery_voltage, event_id)
                  VALUES (@Time,@VehicleId,@Lat,@Lng,@Speed,@Heading,
                          @Ignition,@Sat,@Gsm,@Batt,@EvId)",
                new { Time = rec.Timestamp, VehicleId = vehicle.Id,
                      Lat = rec.Latitude, Lng = rec.Longitude, Speed = rec.Speed,
                      Heading = rec.Heading, Ignition = rec.Ignition,
                      Sat = rec.Satellites, Gsm = rec.GsmSignal,
                      Batt = rec.BatteryVoltage > 0 ? (float?)rec.BatteryVoltage : null,
                      EvId = rec.EventId });

            // 3. Cache in Redis (5 min TTL)
            var update = new LocationUpdate
            {
                VehicleId = vehicle.Id,  VehicleNo = vehicle.VehicleNo,
                PsName    = vehicle.PsName, ZoneName  = vehicle.ZoneName,
                Latitude  = rec.Latitude,  Longitude = rec.Longitude,
                Speed     = rec.Speed,     Heading   = rec.Heading,
                Ignition  = rec.Ignition,  Status    = rec.Status,
                UpdatedAt = rec.Timestamp
            };
            await _redis.StringSetAsync(
                $"live:{vehicle.Id}",
                JsonSerializer.Serialize(update),
                TimeSpan.FromMinutes(5));

            // 4. Push via SignalR to all clients + vehicle-specific group
            await _hub.Clients.All.SendAsync("LocationUpdate", update);
            await _hub.Clients.Group($"vehicle_{vehicle.Id}").SendAsync("VehicleUpdate", update);

            // 5. Alert checks
            await CheckAlertsAsync(vehicle, rec, conn);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[LocationService] Error for IMEI {Imei}", imei);
        }
    }

    private async Task CheckAlertsAsync(Vehicle vehicle, AvlRecord rec,
        Npgsql.NpgsqlConnection conn)
    {
        var alerts = new List<(string Type, string Msg)>();

        // Tow: ignition OFF but moving
        if (!rec.Ignition && rec.Speed > 10)
            alerts.Add(("Tow",
                $"Vehicle {vehicle.VehicleNo} may be towed. Speed: {rec.Speed} km/h, ignition OFF"));

        // Power cut: battery too low
        if (rec.BatteryVoltage > 0 && rec.BatteryVoltage < 3.5f)
            alerts.Add(("PowerCut",
                $"Low battery on {vehicle.VehicleNo}: {rec.BatteryVoltage:F2}V"));

        foreach (var (type, msg) in alerts)
        {
            await conn.ExecuteAsync(
                @"INSERT INTO alerts (vehicle_id, alert_type, message, latitude, longitude)
                  VALUES (@VId, @Type, @Msg, @Lat, @Lng)",
                new { VId = vehicle.Id, Type = type, Msg = msg,
                      Lat = rec.Latitude, Lng = rec.Longitude });

            await _hub.Clients.All.SendAsync("Alert", new
            {
                vehicleNo = vehicle.VehicleNo,
                psName    = vehicle.PsName,
                alertType = type,
                message   = msg,
                latitude  = rec.Latitude,
                longitude = rec.Longitude,
                time      = DateTime.UtcNow
            });
        }
    }
}
