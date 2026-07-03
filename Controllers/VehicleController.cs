using Dapper;
using GpsTracking.Data;
using GpsTracking.Models;
using GpsTracking.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/vehicles")]
[Authorize]
public class VehicleController : ControllerBase
{
    private readonly DbService _db;
    private readonly ScopeService _scope;
    public VehicleController(DbService db, ScopeService scope) { _db = db; _scope = scope; }

    // Combines the request's own zone/ps filters with the caller's role-based scope.
    // A scoped user (e.g. SHO/ACP) can only narrow further within their own scope,
    // never see outside it, regardless of what they pass in the query string.
    private (int? ZoneId, int? PsId) EffectiveFilter(int? requestedZoneId, int? requestedPsId)
    {
        var scope = _scope.Resolve(User);
        if (scope.PsId != null)
            return (scope.ZoneId, scope.PsId); // station-scoped: ps_id always wins
        if (scope.ZoneId != null)
        {
            // zone-scoped: can filter to a ps_id only if that ps is inside their zone;
            // the SQL already joins ps->zone, so passing both is safe — zone check still applies.
            return (scope.ZoneId, requestedPsId);
        }
        return (requestedZoneId, requestedPsId); // citywide: use whatever the caller asked for
    }

    // Shared enriched query used by the base list, by-status, and quickview endpoints.
    // Column aliases match the frontend's `Vehicle` type exactly (camelCase after
    // ASP.NET Core's default System.Text.Json serialization).
    private const string VehicleSelectSql = @"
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
          AND (@PsId   IS NULL OR ps.id = @PsId)
        ORDER BY v.vehicle_no";

    private static List<VehicleWithStatus> ApplyDerivedStatus(IEnumerable<VehicleWithStatus> rows, string? statusFilter = null)
    {
        var result = new List<VehicleWithStatus>();
        foreach (var v in rows)
        {
            if (v.SecondsAgo == null || v.SecondsAgo > 600) v.Status = "NoSignal";
            if (statusFilter != null && !string.Equals(v.Status, statusFilter, StringComparison.OrdinalIgnoreCase)) continue;
            result.Add(v);
        }
        return result;
    }

    // GET /api/vehicles?zone_id=&ps_id=&status=
    [HttpGet]
    public async Task<IActionResult> GetVehicles(
        [FromQuery] int? zone_id,
        [FromQuery] int? ps_id,
        [FromQuery] string? status)
    {
        var (zoneId, psId) = EffectiveFilter(zone_id, ps_id);
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<VehicleWithStatus>(VehicleSelectSql,
            new { ZoneId = zoneId, PsId = psId });

        return Ok(ApplyDerivedStatus(rows, status));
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
        return Ok(row);
    }

    // GET /api/vehicles/by-status?vehtype=RunVeh|IdleVeh|StopVeh|NosignalVeh
    // Matches frontend's getByStatus() call.
    [HttpGet("by-status")]
    public async Task<IActionResult> GetByStatus([FromQuery] string vehtype)
    {
        string? status = vehtype switch
        {
            "RunVeh" => "Running",
            "IdleVeh" => "Idle",
            "StopVeh" => "Stop",
            "NosignalVeh" => "NoSignal",
            _ => null,
        };

        var (zoneId, psId) = EffectiveFilter(null, null);
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<VehicleWithStatus>(VehicleSelectSql,
            new { ZoneId = zoneId, PsId = psId });

        return Ok(ApplyDerivedStatus(rows, status));
    }

    // GET /api/vehicles/quickview?fromstatus=&statezone=&hierarchyid=
    // Matches frontend's getQuickView() call.
    [HttpGet("quickview")]
    public async Task<IActionResult> GetQuickView(
        [FromQuery] string? fromstatus,
        [FromQuery] int? statezone,
        [FromQuery] int? hierarchyid)
    {
        var (zoneId, psId) = EffectiveFilter(statezone, hierarchyid);
        using var conn = _db.Open();
        var rows = await conn.QueryAsync<VehicleWithStatus>(VehicleSelectSql,
            new { ZoneId = zoneId, PsId = psId });

        var statusFilter = string.IsNullOrEmpty(fromstatus) || fromstatus == "All" ? null : fromstatus;
        return Ok(ApplyDerivedStatus(rows, statusFilter));
    }

    // GET /api/vehicles/{id}
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetVehicle(int id)
    {
        const string sql = @"
            SELECT v.id, v.vehicle_no, v.vehicle_type, v.imei,
                   v.ps_id, ps.ps_name, ps.zone_id, z.zone_name,
                   v.driver_name, v.contact_number,
                   ll.latitude, ll.longitude, ll.speed, ll.heading,
                   ll.ignition, ll.status,
                   ll.location_name AS location,
                   ll.updated_at AS since,
                   ll.updated_at AS last_updated
            FROM vehicles v
            LEFT JOIN police_stations ps ON v.ps_id=ps.id
            LEFT JOIN zones z ON ps.zone_id=z.id
            LEFT JOIN live_locations ll ON v.id=ll.vehicle_id
            WHERE v.id=@Id AND v.is_active=TRUE";

        using var conn = _db.Open();
        var vehicle = await conn.QueryFirstOrDefaultAsync<VehicleWithStatus>(sql, new { Id = id });
        if (vehicle == null)
            return NotFound(new { message = "Vehicle not found" });

        var scope = _scope.Resolve(User);
        if (!_scope.AllowsVehicle(scope, vehicle.ZoneId, vehicle.PsId))
            return Forbid();

        return Ok(vehicle);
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
