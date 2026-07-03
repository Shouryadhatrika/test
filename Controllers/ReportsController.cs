using Dapper;
using GpsTracking.Data;
using GpsTracking.Filters;
using GpsTracking.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize]
[ServiceFilter(typeof(VehicleScopeFilter))]
public class ReportsController : ControllerBase
{
    private readonly DbService _db;
    public ReportsController(DbService db) => _db = db;

    // Builds the {columns, rows} shape the frontend's ReportTable/ExportButtons expect.
    private static ReportTableDto Table(IEnumerable<(string Column, Func<object, object?> Get)> spec, IEnumerable<object> items)
    {
        var specList = spec.ToList();
        var dto = new ReportTableDto { Columns = specList.Select(s => s.Column).ToList() };
        foreach (var item in items)
        {
            var row = new Dictionary<string, object?>();
            foreach (var (col, get) in specList) row[col] = get(item);
            dto.Rows.Add(row);
        }
        return dto;
    }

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

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Total Distance (km)", o => ((DistanceReportResult)o).TotalDistanceKm),
            ("Max Speed (km/h)", o => ((DistanceReportResult)o).MaxSpeed),
            ("Avg Speed (km/h)", o => ((DistanceReportResult)o).AvgSpeed),
        }, new object[] { row });

        return Ok(table);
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

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Date Time", o => ((SpeedReportRow)o).Time),
            ("Latitude", o => ((SpeedReportRow)o).Latitude),
            ("Longitude", o => ((SpeedReportRow)o).Longitude),
            ("Speed (km/h)", o => ((SpeedReportRow)o).Speed),
            ("Threshold", o => threshold),
            ("Heading", o => ((SpeedReportRow)o).Heading),
        }, rows.Cast<object>());

        return Ok(table);
    }

    // ── 3. Stoppage ─────────────────────────────────────────────
    [HttpGet("stoppage")]
    public async Task<IActionResult> Stoppage(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from,
        [FromQuery] DateTime to, [FromQuery] int duration = 5)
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
            new { V = vehicle_id, F = from, T = to, Min = duration });

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Start Time", o => ((StoppageRow)o).StartTime),
            ("End Time", o => ((StoppageRow)o).EndTime),
            ("Latitude", o => ((StoppageRow)o).Latitude),
            ("Longitude", o => ((StoppageRow)o).Longitude),
            ("Duration (min)", o => Math.Round(((StoppageRow)o).DurationMin, 1)),
        }, rows.Cast<object>());

        return Ok(table);
    }

    // ── 4. Idle ─────────────────────────────────────────────────
    [HttpGet("idle")]
    public async Task<IActionResult> Idle(
        [FromQuery] int vehicle_id, [FromQuery] DateTime from,
        [FromQuery] DateTime to, [FromQuery] int duration = 5)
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
            new { V = vehicle_id, F = from, T = to, Min = duration });

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Start Time", o => ((StoppageRow)o).StartTime),
            ("End Time", o => ((StoppageRow)o).EndTime),
            ("Latitude", o => ((StoppageRow)o).Latitude),
            ("Longitude", o => ((StoppageRow)o).Longitude),
            ("Idle Duration (min)", o => Math.Round(((StoppageRow)o).DurationMin, 1)),
        }, rows.Cast<object>());

        return Ok(table);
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

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Date Time", o => ((Alert)o).CreatedAt),
            ("Event", o => ((Alert)o).Message),
            ("Latitude", o => ((Alert)o).Latitude),
            ("Longitude", o => ((Alert)o).Longitude),
        }, rows.Cast<object>());

        return Ok(table);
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

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Date Time", o => ((LocationHistory)o).Time),
            ("Latitude", o => ((LocationHistory)o).Latitude),
            ("Longitude", o => ((LocationHistory)o).Longitude),
            ("Speed", o => ((LocationHistory)o).Speed),
            ("Heading", o => ((LocationHistory)o).Heading),
            ("Ignition", o => ((LocationHistory)o).Ignition ? "ON" : "OFF"),
            ("Satellites", o => ((LocationHistory)o).Satellites),
        }, rows.Cast<object>());

        return Ok(table);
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

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Date Time", o => ((LocationHistory)o).Time),
            ("Event ID", o => ((LocationHistory)o).EventId),
            ("Latitude", o => ((LocationHistory)o).Latitude),
            ("Longitude", o => ((LocationHistory)o).Longitude),
            ("Speed", o => ((LocationHistory)o).Speed),
            ("Ignition", o => ((LocationHistory)o).Ignition ? "ON" : "OFF"),
        }, rows.Cast<object>());

        return Ok(table);
    }

    // ── 8. Day Summary ──────────────────────────────────────────
    [HttpGet("day-summary")]
    public async Task<IActionResult> DaySummary(
        [FromQuery] int vehicle_id, [FromQuery] string date)
    {
        if (!DateTime.TryParse(date, out var day))
            return BadRequest(new { message = "date must be a valid date (e.g. 2026-07-01)" });

        var from = day.Date;
        var to   = day.Date.AddDays(1).AddSeconds(-1);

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

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Hour", o => ((DaySummaryRow)o).Hour),
            ("Max Speed", o => ((DaySummaryRow)o).MaxSpeed),
            ("Avg Speed", o => ((DaySummaryRow)o).AvgSpeed),
            ("Ignition On Pings", o => ((DaySummaryRow)o).IgnitionOnPings),
            ("Ignition Off Pings", o => ((DaySummaryRow)o).IgnitionOffPings),
        }, rows.Cast<object>());

        return Ok(table);
    }

    // ── 9. Month Summary ────────────────────────────────────────
    [HttpGet("month-summary")]
    public async Task<IActionResult> MonthSummary(
        [FromQuery] int vehicle_id, [FromQuery] int year, [FromQuery] int month)
    {
        if (month is < 1 or > 12)
            return BadRequest(new { message = "month must be between 1 and 12" });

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

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Day", o => ((MonthSummaryRow)o).Day),
            ("Max Speed", o => ((MonthSummaryRow)o).MaxSpeed),
            ("Active Pings", o => ((MonthSummaryRow)o).ActivePings),
            ("Total Pings", o => ((MonthSummaryRow)o).TotalPings),
        }, rows.Cast<object>());

        return Ok(table);
    }

    // ── 10. Month / Day split ───────────────────────────────────
    // Per-day distance + trip count within a month. ("Trip" = an ignition-off → ignition-on transition.)
    [HttpGet("month-day-split")]
    public async Task<IActionResult> MonthDaySplit(
        [FromQuery] int vehicle_id, [FromQuery] int year, [FromQuery] int month)
    {
        if (month is < 1 or > 12)
            return BadRequest(new { message = "month must be between 1 and 12" });

        using var conn = _db.Open();
        var rows = await conn.QueryAsync<MonthDaySplitRow>(@"
            WITH segs AS (
              SELECT time, ignition, speed,
                DATE_TRUNC('day', time) AS day,
                2*6371*ASIN(SQRT(
                  POWER(SIN(RADIANS(latitude-LAG(latitude)OVER(PARTITION BY DATE_TRUNC('day',time) ORDER BY time))/2),2)+
                  COS(RADIANS(LAG(latitude)OVER(PARTITION BY DATE_TRUNC('day',time) ORDER BY time)))*COS(RADIANS(latitude))*
                  POWER(SIN(RADIANS(longitude-LAG(longitude)OVER(PARTITION BY DATE_TRUNC('day',time) ORDER BY time))/2),2)
                )) AS km,
                CASE WHEN ignition=TRUE AND LAG(ignition) OVER (PARTITION BY DATE_TRUNC('day',time) ORDER BY time) = FALSE
                     THEN 1 ELSE 0 END AS trip_start
              FROM location_history
              WHERE vehicle_id=@V AND EXTRACT(YEAR FROM time)=@Y AND EXTRACT(MONTH FROM time)=@M
            )
            SELECT day,
                   ROUND(COALESCE(SUM(km),0)::numeric,1) AS distance_km,
                   SUM(trip_start) AS trips,
                   ROUND(MAX(speed)::numeric,1) AS max_speed
            FROM segs GROUP BY day ORDER BY day",
            new { V = vehicle_id, Y = year, M = month });

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Date", o => ((MonthDaySplitRow)o).Day),
            ("Distance (km)", o => ((MonthDaySplitRow)o).DistanceKm),
            ("Trips", o => ((MonthDaySplitRow)o).Trips),
            ("Max Speed", o => ((MonthDaySplitRow)o).MaxSpeed),
        }, rows.Cast<object>());

        return Ok(table);
    }

    // ── 11. Day / Hour split ────────────────────────────────────
    // Per-hour distance + running/idle/stop minutes within a single day.
    [HttpGet("day-hour-split")]
    public async Task<IActionResult> DayHourSplit(
        [FromQuery] int vehicle_id, [FromQuery] string date)
    {
        if (!DateTime.TryParse(date, out var day))
            return BadRequest(new { message = "date must be a valid date (e.g. 2026-07-01)" });

        var from = day.Date;
        var to   = day.Date.AddDays(1).AddSeconds(-1);

        using var conn = _db.Open();
        var rows = await conn.QueryAsync<DayHourSplitRow>(@"
            WITH segs AS (
              SELECT time, ignition, speed,
                DATE_TRUNC('hour', time) AS hour,
                2*6371*ASIN(SQRT(
                  POWER(SIN(RADIANS(latitude-LAG(latitude)OVER(PARTITION BY DATE_TRUNC('hour',time) ORDER BY time))/2),2)+
                  COS(RADIANS(LAG(latitude)OVER(PARTITION BY DATE_TRUNC('hour',time) ORDER BY time)))*COS(RADIANS(latitude))*
                  POWER(SIN(RADIANS(longitude-LAG(longitude)OVER(PARTITION BY DATE_TRUNC('hour',time) ORDER BY time))/2),2)
                )) AS km
              FROM location_history
              WHERE vehicle_id=@V AND time BETWEEN @F AND @T
            )
            SELECT hour,
                   ROUND(COALESCE(SUM(km),0)::numeric,1) AS distance_km,
                   COUNT(*) FILTER(WHERE ignition=TRUE  AND speed>=5) AS running_pings,
                   COUNT(*) FILTER(WHERE ignition=TRUE  AND speed<5)  AS idle_pings,
                   COUNT(*) FILTER(WHERE ignition=FALSE AND speed<5)  AS stop_pings
            FROM segs GROUP BY hour ORDER BY hour",
            new { V = vehicle_id, F = from, T = to });

        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Hour", o => ((DayHourSplitRow)o).Hour),
            ("Distance (km)", o => ((DayHourSplitRow)o).DistanceKm),
            ("Running (min)", o => ((DayHourSplitRow)o).RunningPings),
            ("Idle (min)", o => ((DayHourSplitRow)o).IdlePings),
            ("Stop (min)", o => ((DayHourSplitRow)o).StopPings),
        }, rows.Cast<object>());

        return Ok(table);
    }

    // ── 12. Performance ─────────────────────────────────────────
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

        var items = row == null ? Array.Empty<object>() : new object[] { row };
        var table = Table(new (string, Func<object, object?>)[]
        {
            ("Vehicle No", o => ((PerformanceResult)o).VehicleNo),
            ("Police Station", o => ((PerformanceResult)o).PsName),
            ("Max Speed", o => ((PerformanceResult)o).MaxSpeed),
            ("Avg Speed", o => ((PerformanceResult)o).AvgSpeed),
            ("Ignition On Pings", o => ((PerformanceResult)o).IgnitionOnPings),
            ("Overspeed Events", o => ((PerformanceResult)o).OverspeedEvents),
            ("Hours Tracked", o => ((PerformanceResult)o).HoursTracked),
        }, items);

        return Ok(table);
    }

    private class MonthDaySplitRow
    {
        public DateTime Day { get; set; }
        public double DistanceKm { get; set; }
        public long Trips { get; set; }
        public float MaxSpeed { get; set; }
    }

    private class DayHourSplitRow
    {
        public DateTime Hour { get; set; }
        public double DistanceKm { get; set; }
        public long RunningPings { get; set; }
        public long IdlePings { get; set; }
        public long StopPings { get; set; }
    }
}
