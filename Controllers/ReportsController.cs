using Dapper;
using GpsTracking.Data;
using GpsTracking.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly DbService _db;
    public ReportsController(DbService db) => _db = db;

    // ── 1. Distance ─────────────────────────────────────────────
    [HttpGet("distance")]
    public async Task<IActionResult> Distance(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from, [FromQuery] DateTime to)
    {
        using var conn = _db.Open();
        var row = await conn.QueryFirstAsync<DistanceReportResult>(@"
            WITH segs AS (
              SELECT 2*6371*ASIN(SQRT(
                POWER(SIN(RADIANS(latitude-LAG(latitude)OVER(ORDER BY time))/2),2)+
                COS(RADIANS(LAG(latitude)OVER(ORDER BY time)))*COS(RADIANS(latitude))*
                POWER(SIN(RADIANS(longitude-LAG(longitude)OVER(ORDER BY time))/2),2)
              )) AS km, speed
              FROM location_history
              WHERE vehicle_id=@V AND time BETWEEN @F AND @T
            )
            SELECT ROUND(COALESCE(SUM(km),0)::numeric,2) AS total_distance_km,
                   ROUND(MAX(speed)::numeric,1) AS max_speed,
                   ROUND(AVG(speed) FILTER(WHERE speed>0)::numeric,1) AS avg_speed",
            new { V = vehicle_id, F = from, T = to });

        return Ok(new ApiResponse<DistanceReportResult> { Success = true, Data = row });
    }

    // ── 2. Speed ────────────────────────────────────────────────
    [HttpGet("speed")]
    public async Task<IActionResult> Speed(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from,
        [FromQuery] DateTime to, [FromQuery] int threshold = 60)
    {
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<SpeedReportRow>(@"
            SELECT time, latitude, longitude, speed, heading
            FROM location_history
            WHERE vehicle_id=@V AND time BETWEEN @F AND @T AND speed>=@Thr
            ORDER BY time",
            new { V = vehicle_id, F = from, T = to, Thr = threshold });

        return Ok(new ApiResponse<IEnumerable<SpeedReportRow>>
            { Success = true, Data = rows, Count = rows.Count() });
    }

    // ── 3. Stoppage ─────────────────────────────────────────────
    [HttpGet("stoppage")]
    public async Task<IActionResult> Stoppage(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from,
        [FromQuery] DateTime to, [FromQuery] int min_minutes = 5)
    {
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<StoppageRow>(@"
            WITH runs AS (
              SELECT time, latitude, longitude, ignition, speed,
                SUM(CASE WHEN ignition=FALSE AND speed<5 THEN 0 ELSE 1 END)
                OVER(ORDER BY time) AS grp
              FROM location_history
              WHERE vehicle_id=@V AND time BETWEEN @F AND @T
            ),
            groups AS (
              SELECT grp, MIN(time) AS start_time, MAX(time) AS end_time,
                MIN(latitude) AS latitude, MIN(longitude) AS longitude,
                EXTRACT(EPOCH FROM(MAX(time)-MIN(time)))/60 AS duration_min
              FROM runs WHERE ignition=FALSE AND speed<5 GROUP BY grp
            )
            SELECT * FROM groups WHERE duration_min>=@Min ORDER BY start_time",
            new { V = vehicle_id, F = from, T = to, Min = min_minutes });

        return Ok(new ApiResponse<IEnumerable<StoppageRow>>
            { Success = true, Data = rows, Count = rows.Count() });
    }

    // ── 4. Idle ─────────────────────────────────────────────────
    [HttpGet("idle")]
    public async Task<IActionResult> Idle(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from,
        [FromQuery] DateTime to, [FromQuery] int min_minutes = 5)
    {
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<StoppageRow>(@"
            WITH runs AS (
              SELECT time, latitude, longitude, ignition, speed,
                SUM(CASE WHEN ignition=TRUE AND speed<5 THEN 0 ELSE 1 END)
                OVER(ORDER BY time) AS grp
              FROM location_history
              WHERE vehicle_id=@V AND time BETWEEN @F AND @T
            ),
            groups AS (
              SELECT grp, MIN(time) AS start_time, MAX(time) AS end_time,
                MIN(latitude) AS latitude, MIN(longitude) AS longitude,
                EXTRACT(EPOCH FROM(MAX(time)-MIN(time)))/60 AS duration_min
              FROM runs WHERE ignition=TRUE AND speed<5 GROUP BY grp
            )
            SELECT * FROM groups WHERE duration_min>=@Min ORDER BY start_time",
            new { V = vehicle_id, F = from, T = to, Min = min_minutes });

        return Ok(new ApiResponse<IEnumerable<StoppageRow>>
            { Success = true, Data = rows, Count = rows.Count() });
    }

    // ── 5. Geofence ─────────────────────────────────────────────
    [HttpGet("geofence")]
    public async Task<IActionResult> Geofence(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from, [FromQuery] DateTime to)
    {
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<Alert>(@"
            SELECT a.created_at AS created_at, a.alert_type, a.message,
                   a.latitude, a.longitude
            FROM alerts a
            WHERE a.vehicle_id=@V AND a.alert_type='Geofence'
              AND a.created_at BETWEEN @F AND @T
            ORDER BY a.created_at",
            new { V = vehicle_id, F = from, T = to });

        return Ok(new ApiResponse<IEnumerable<Alert>>
            { Success = true, Data = rows, Count = rows.Count() });
    }

    // ── 6. Movement Detail ──────────────────────────────────────
    [HttpGet("movement-detail")]
    public async Task<IActionResult> MovementDetail(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from, [FromQuery] DateTime to)
    {
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<LocationHistory>(@"
            SELECT time, latitude, longitude, speed, heading, ignition, satellites
            FROM location_history
            WHERE vehicle_id=@V AND time BETWEEN @F AND @T
            ORDER BY time",
            new { V = vehicle_id, F = from, T = to });

        return Ok(new ApiResponse<IEnumerable<LocationHistory>>
            { Success = true, Data = rows, Count = rows.Count() });
    }

    // ── 7. Event Details ────────────────────────────────────────
    [HttpGet("events")]
    public async Task<IActionResult> Events(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from, [FromQuery] DateTime to)
    {
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<LocationHistory>(@"
            SELECT time, event_id, latitude, longitude, speed, ignition
            FROM location_history
            WHERE vehicle_id=@V AND time BETWEEN @F AND @T AND event_id!=0
            ORDER BY time",
            new { V = vehicle_id, F = from, T = to });

        return Ok(new ApiResponse<IEnumerable<LocationHistory>>
            { Success = true, Data = rows, Count = rows.Count() });
    }

    // ── 8. Day Summary ──────────────────────────────────────────
    [HttpGet("day-summary")]
    public async Task<IActionResult> DaySummary(
        [FromQuery] int vehicle_id, [FromQuery] string date)
    {
        var from = DateTime.Parse(date + " 00:00:00");
        var to   = DateTime.Parse(date + " 23:59:59");

        using var conn = _db.Open();
        var rows = await conn.QueryAsync<DaySummaryRow>(@"
            SELECT DATE_TRUNC('hour',time) AS hour,
                   ROUND(MAX(speed)::numeric,1) AS max_speed,
                   ROUND(AVG(speed) FILTER(WHERE speed>0)::numeric,1) AS avg_speed,
                   COUNT(*) FILTER(WHERE ignition=TRUE) AS ignition_on_pings,
                   COUNT(*) FILTER(WHERE ignition=FALSE) AS ignition_off_pings
            FROM location_history
            WHERE vehicle_id=@V AND time BETWEEN @F AND @T
            GROUP BY DATE_TRUNC('hour',time) ORDER BY 1",
            new { V = vehicle_id, F = from, T = to });

        return Ok(new ApiResponse<IEnumerable<DaySummaryRow>> { Success = true, Data = rows });
    }

    // ── 9. Month Summary ────────────────────────────────────────
    [HttpGet("month-summary")]
    public async Task<IActionResult> MonthSummary(
        [FromQuery] int vehicle_id, [FromQuery] int year, [FromQuery] int month)
    {
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<MonthSummaryRow>(@"
            SELECT DATE_TRUNC('day',time) AS day,
                   ROUND(MAX(speed)::numeric,1) AS max_speed,
                   COUNT(*) FILTER(WHERE ignition=TRUE) AS active_pings,
                   COUNT(*) AS total_pings
            FROM location_history
            WHERE vehicle_id=@V
              AND EXTRACT(YEAR FROM time)=@Y
              AND EXTRACT(MONTH FROM time)=@M
            GROUP BY DATE_TRUNC('day',time) ORDER BY 1",
            new { V = vehicle_id, Y = year, M = month });

        return Ok(new ApiResponse<IEnumerable<MonthSummaryRow>> { Success = true, Data = rows });
    }

    // ── 10. Performance ─────────────────────────────────────────
    [HttpGet("performance")]
    public async Task<IActionResult> Performance(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from, [FromQuery] DateTime to)
    {
        using var conn = _db.Open();
        var row = await conn.QueryFirstOrDefaultAsync<PerformanceResult>(@"
            SELECT v.vehicle_no, ps.ps_name,
                   ROUND(MAX(lh.speed)::numeric,1) AS max_speed,
                   ROUND(AVG(lh.speed) FILTER(WHERE lh.speed>0)::numeric,1) AS avg_speed,
                   COUNT(*) FILTER(WHERE lh.ignition=TRUE) AS ignition_on_pings,
                   COUNT(*) FILTER(WHERE lh.speed>80) AS overspeed_events,
                   ROUND(EXTRACT(EPOCH FROM(MAX(lh.time)-MIN(lh.time)))/3600,2) AS hours_tracked
            FROM location_history lh
            JOIN vehicles v ON v.id=lh.vehicle_id
            LEFT JOIN police_stations ps ON v.ps_id=ps.id
            WHERE lh.vehicle_id=@V AND lh.time BETWEEN @F AND @T
            GROUP BY v.vehicle_no, ps.ps_name",
            new { V = vehicle_id, F = from, T = to });

        return Ok(new ApiResponse<PerformanceResult?> { Success = true, Data = row });
    }
}
