using Dapper;
using GpsTracking.Data;
using GpsTracking.Models;
using GpsTracking.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;
using System.Text.Json;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/live")]
[Authorize]
public class LiveController : ControllerBase
{
    private readonly DbService _db;
    private readonly IDatabase _redis;
    private readonly ScopeService _scope;

    public LiveController(DbService db, IConnectionMultiplexer redis, ScopeService scope)
    {
        _db    = db;
        _redis = redis.GetDatabase();
        _scope = scope;
    }

    // GET /api/live?selectedZone=&action=
    // Matches frontend's getLive() call — shape matches `Vehicle` type exactly
    // (same enriched query as VehicleController so id/psId/zoneId/driver info are present).
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? selectedZone, [FromQuery] string? action)
    {
        var scope = _scope.Resolve(User);
        // A scoped caller can only narrow within their own zone/station, never widen past it.
        int? effectiveZone = scope.PsId != null ? scope.ZoneId : (scope.ZoneId ?? selectedZone);
        int? effectivePs = scope.PsId;

        const string sql = @"
            SELECT v.id, v.vehicle_no, v.vehicle_type, v.imei,
                   v.ps_id, ps.ps_name, ps.zone_id, z.zone_name,
                   v.driver_name, v.contact_number,
                   ll.latitude, ll.longitude, ll.speed, ll.heading,
                   ll.ignition, ll.status,
                   ll.location_name AS location,
                   ll.updated_at AS since,
                   ll.updated_at AS last_updated,
                   EXTRACT(EPOCH FROM (NOW() - ll.updated_at)) AS seconds_ago
            FROM vehicles v
            LEFT JOIN police_stations ps ON v.ps_id = ps.id
            LEFT JOIN zones z ON ps.zone_id = z.id
            LEFT JOIN live_locations ll ON v.id = ll.vehicle_id
            WHERE v.is_active = TRUE
              AND (@ZoneId IS NULL OR ps.zone_id = @ZoneId)
              AND (@PsId IS NULL OR ps.id = @PsId)
            ORDER BY v.vehicle_no";

        using var conn = _db.Open();
        var rows = (await conn.QueryAsync<VehicleWithStatus>(sql,
            new { ZoneId = effectiveZone, PsId = effectivePs })).ToList();

        foreach (var v in rows)
            if (v.SecondsAgo == null || v.SecondsAgo > 600) v.Status = "NoSignal";

        return Ok(rows);
    }

    // GET /api/live/{vehicleId}
    [HttpGet("{vehicleId:int}")]
    public async Task<IActionResult> GetOne(int vehicleId)
    {
        if (!await VehicleInScopeAsync(vehicleId))
            return Forbid();

        var val = await _redis.StringGetAsync($"live:{vehicleId}");
        if (val.HasValue)
        {
            var data = JsonSerializer.Deserialize<LocationUpdate>(val!);
            return Ok(data);
        }

        using var conn = _db.Open();
        var row = await conn.QueryFirstOrDefaultAsync<VehicleWithStatus>(
            @"SELECT v.id, v.vehicle_no, ll.latitude, ll.longitude, ll.speed, ll.heading,
                     ll.ignition, ll.status, ll.location_name AS location,
                     ll.updated_at AS since, ll.updated_at AS last_updated, ps.ps_name
              FROM vehicles v
              LEFT JOIN live_locations ll ON v.id=ll.vehicle_id
              LEFT JOIN police_stations ps ON v.ps_id=ps.id
              WHERE v.id=@Id", new { Id = vehicleId });

        if (row == null)
            return NotFound(new { message = "No live data" });

        return Ok(row);
    }

    // GET /api/live/history?vehicleId=&fromDate=&toDate=
    // Matches frontend's getHistory() call exactly (param names + response shape).
    [HttpGet("history")]
    [HttpGet("/api/history")] // kept as an alias for any older callers
    public async Task<IActionResult> GetHistory(
        [FromQuery] int vehicleId,
        [FromQuery] DateTime fromDate,
        [FromQuery] DateTime toDate)
    {
        if (!await VehicleInScopeAsync(vehicleId))
            return Forbid();

        if (toDate < fromDate)
            return BadRequest(new { message = "toDate must not be before fromDate" });

        using var conn = _db.Open();

        var vehicleNo = await conn.QueryFirstOrDefaultAsync<string>(
            "SELECT vehicle_no FROM vehicles WHERE id=@Id", new { Id = vehicleId }) ?? "";

        var points = (await conn.QueryAsync<RoutePoint>(@"
            SELECT time AS timestamp, latitude, longitude, speed
            FROM location_history
            WHERE vehicle_id=@V AND time BETWEEN @F AND @T
              AND latitude != 0 AND longitude != 0
            ORDER BY time ASC",
            new { V = vehicleId, F = fromDate, T = toDate })).ToList();

        var agg = await conn.QueryFirstOrDefaultAsync<HistoryAggRow>(@"
            WITH segs AS (
              SELECT time, ignition, speed,
                2*6371*ASIN(SQRT(
                  POWER(SIN(RADIANS(latitude-LAG(latitude)OVER(ORDER BY time))/2),2)+
                  COS(RADIANS(LAG(latitude)OVER(ORDER BY time)))*COS(RADIANS(latitude))*
                  POWER(SIN(RADIANS(longitude-LAG(longitude)OVER(ORDER BY time))/2),2)
                )) AS km
              FROM location_history
              WHERE vehicle_id=@V AND time BETWEEN @F AND @T
            )
            SELECT
              COALESCE(SUM(km),0) AS total_distance_km,
              COALESCE(SUM(CASE WHEN ignition=TRUE  AND speed>=5 THEN 1 ELSE 0 END),0) AS running_pings,
              COALESCE(SUM(CASE WHEN ignition=TRUE  AND speed<5  THEN 1 ELSE 0 END),0) AS idle_pings,
              COALESCE(SUM(CASE WHEN ignition=FALSE AND speed<5  THEN 1 ELSE 0 END),0) AS stop_pings
            FROM segs",
            new { V = vehicleId, F = fromDate, T = toDate });

        var summary = new HistorySummary
        {
            VehicleNo = vehicleNo,
            StartTime = points.Count > 0 ? points[0].Timestamp : (DateTime?)null,
            EndTime = points.Count > 0 ? points[^1].Timestamp : (DateTime?)null,
            Distance = $"{(agg?.TotalDistanceKm ?? 0):0.0} km",
            TravelTime = FormatMinutes((agg?.RunningPings ?? 0)), // each ping ~= 1 min interval
            IdleTime = FormatMinutes((agg?.IdlePings ?? 0)),
            StopTime = FormatMinutes((agg?.StopPings ?? 0)),
        };

        return Ok(new HistoryResponseDto { Summary = summary, Route = points });
    }

    private static string FormatMinutes(long minutes)
    {
        var h = minutes / 60;
        var m = minutes % 60;
        return h > 0 ? $"{h}h {m}m" : $"{m}m";
    }

    // Confirms vehicleId exists and falls within the caller's role-based scope.
    // Returns true for citywide roles (JC/DCP) as long as the vehicle exists.
    private async Task<bool> VehicleInScopeAsync(int vehicleId)
    {
        using var conn = _db.Open();
        var v = await conn.QueryFirstOrDefaultAsync<VehicleScopeRow>(
            @"SELECT v.ps_id AS PsId, ps.zone_id AS ZoneId
              FROM vehicles v LEFT JOIN police_stations ps ON v.ps_id = ps.id
              WHERE v.id = @Id", new { Id = vehicleId });

        if (v == null) return false; // vehicle doesn't exist -> caller gets a 403/404 either way
        var scope = _scope.Resolve(User);
        return _scope.AllowsVehicle(scope, v.ZoneId, v.PsId);
    }

    private class VehicleScopeRow
    {
        public int? PsId { get; set; }
        public int? ZoneId { get; set; }
    }

    private class HistoryAggRow
    {
        public double TotalDistanceKm { get; set; }
        public long RunningPings { get; set; }
        public long IdlePings { get; set; }
        public long StopPings { get; set; }
    }
}
