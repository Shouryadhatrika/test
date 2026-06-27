using Dapper;
using GpsTracking.Data;
using GpsTracking.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/vehicles")]

public class VehicleController : ControllerBase
{
    private readonly DbService _db;
    public VehicleController(DbService db) => _db = db;

    // GET /api/vehicles?zone_id=&ps_id=&status=
    [HttpGet]
    public async Task<IActionResult> GetVehicles(
        [FromQuery] int? zone_id,
        [FromQuery] int? ps_id,
        [FromQuery] string? status)
    {
        var sql = @"
            SELECT v.id, v.vehicle_no, v.vehicle_type, v.imei,
                   ps.ps_name, z.zone_name,
                   ll.latitude, ll.longitude, ll.speed, ll.heading,
                   ll.ignition, ll.status, ll.updated_at,
                   EXTRACT(EPOCH FROM (NOW() - ll.updated_at)) AS seconds_ago
            FROM vehicles v
            LEFT JOIN police_stations ps ON v.ps_id = ps.id
            LEFT JOIN zones z ON ps.zone_id = z.id
            LEFT JOIN live_locations ll ON v.id = ll.vehicle_id
            WHERE v.is_active = TRUE
              AND (@ZoneId IS NULL OR z.id = @ZoneId)
              AND (@PsId   IS NULL OR ps.id = @PsId)
            ORDER BY v.vehicle_no";

        using var conn = _db.Open();
        var rows = await conn.QueryAsync<VehicleWithStatus>(sql,
            new { ZoneId = zone_id, PsId = ps_id });

        var vehicles = rows.Select(v =>
        {
            if (v.SecondsAgo > 600) v.Status = "NoSignal";
            if (status != null && v.Status != status) return null;
            return v;
        }).Where(v => v != null).ToList();

        return Ok(new ApiResponse<IEnumerable<VehicleWithStatus?>>
        {
            Success = true, Data = vehicles, Count = vehicles.Count
        });
    }

    // GET /api/vehicles/status-count
    [HttpGet("status-count")]
    public async Task<IActionResult> GetStatusCount()
    {
        const string sql = @"
            SELECT
              COUNT(*) FILTER (WHERE ll.status='Running'
                AND EXTRACT(EPOCH FROM(NOW()-ll.updated_at))<600) AS running,
              COUNT(*) FILTER (WHERE ll.status='Idle'
                AND EXTRACT(EPOCH FROM(NOW()-ll.updated_at))<600) AS idle,
              COUNT(*) FILTER (WHERE ll.status='Stop'
                AND EXTRACT(EPOCH FROM(NOW()-ll.updated_at))<600) AS stop,
              COUNT(*) FILTER (WHERE ll.updated_at IS NULL
                OR EXTRACT(EPOCH FROM(NOW()-ll.updated_at))>=600) AS no_signal,
              COUNT(*) AS total
            FROM vehicles v
            LEFT JOIN live_locations ll ON v.id=ll.vehicle_id
            WHERE v.is_active=TRUE";

        using var conn = _db.Open();
        var row = await conn.QueryFirstAsync<StatusCount>(sql);
        return Ok(new ApiResponse<StatusCount> { Success = true, Data = row });
    }

    // GET /api/vehicles/{id}
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetVehicle(int id)
    {
        const string sql = @"
            SELECT v.id, v.vehicle_no, v.vehicle_type, v.imei,
                   ps.ps_name, z.zone_name,
                   ll.latitude, ll.longitude, ll.speed, ll.heading,
                   ll.ignition, ll.status, ll.updated_at
            FROM vehicles v
            LEFT JOIN police_stations ps ON v.ps_id=ps.id
            LEFT JOIN zones z ON ps.zone_id=z.id
            LEFT JOIN live_locations ll ON v.id=ll.vehicle_id
            WHERE v.id=@Id AND v.is_active=TRUE";

        using var conn = _db.Open();
        var vehicle = await conn.QueryFirstOrDefaultAsync<VehicleWithStatus>(sql, new { Id = id });
        if (vehicle == null)
            return NotFound(new ApiResponse<object> { Success = false, Message = "Vehicle not found" });

        return Ok(new ApiResponse<VehicleWithStatus> { Success = true, Data = vehicle });
    }
}

[ApiController]
[Route("api/zones")]
[Authorize]
public class ZoneController : ControllerBase
{
    private readonly DbService _db;
    public ZoneController(DbService db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetZones()
    {
        using var conn = _db.Open();
        var zones = await conn.QueryAsync<Zone>("SELECT id, zone_name FROM zones ORDER BY zone_name");
        return Ok(new ApiResponse<IEnumerable<Zone>> { Success = true, Data = zones });
    }
}

[ApiController]
[Route("api/police-stations")]
[Authorize]
public class PoliceStationController : ControllerBase
{
    private readonly DbService _db;
    public PoliceStationController(DbService db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetPS([FromQuery] int? zone_id)
    {
        var sql = "SELECT id, zone_id, ps_name FROM police_stations" +
                  (zone_id.HasValue ? " WHERE zone_id=@ZoneId" : "") +
                  " ORDER BY ps_name";
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<PoliceStation>(sql, new { ZoneId = zone_id });
        return Ok(new ApiResponse<IEnumerable<PoliceStation>> { Success = true, Data = rows });
    }
}
