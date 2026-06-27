using Dapper;
using GpsTracking.Data;
using GpsTracking.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;
using System.Text.Json;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/live")]

public class LiveController : ControllerBase
{
    private readonly DbService _db;
    private readonly IDatabase _redis;

    public LiveController(DbService db, IConnectionMultiplexer redis)
    {
        _db    = db;
        _redis = redis.GetDatabase();
    }

    // GET /api/live — all vehicles' live positions (from Redis cache)
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        using var conn = _db.Open();
        var ids = await conn.QueryAsync<int>(
            "SELECT id FROM vehicles WHERE is_active=TRUE");

        var list = new List<LocationUpdate>();
        foreach (var id in ids)
        {
            var val = await _redis.StringGetAsync($"live:{id}");
            if (val.HasValue)
                list.Add(JsonSerializer.Deserialize<LocationUpdate>(val!)!);
        }

        return Ok(new ApiResponse<List<LocationUpdate>>
        {
            Success = true, Data = list, Count = list.Count
        });
    }

    // GET /api/live/{vehicleId}
    [HttpGet("{vehicleId:int}")]
    public async Task<IActionResult> GetOne(int vehicleId)
    {
        var val = await _redis.StringGetAsync($"live:{vehicleId}");
        if (val.HasValue)
        {
            var data = JsonSerializer.Deserialize<LocationUpdate>(val!);
            return Ok(new ApiResponse<LocationUpdate> { Success = true, Data = data });
        }

        // Fallback to DB
        using var conn = _db.Open();
        var row = await conn.QueryFirstOrDefaultAsync<VehicleWithStatus>(
            @"SELECT ll.*, v.vehicle_no, ps.ps_name
              FROM live_locations ll
              JOIN vehicles v ON v.id=ll.vehicle_id
              LEFT JOIN police_stations ps ON v.ps_id=ps.id
              WHERE ll.vehicle_id=@Id", new { Id = vehicleId });

        if (row == null)
            return NotFound(new ApiResponse<object> { Success = false, Message = "No live data" });

        return Ok(new ApiResponse<VehicleWithStatus> { Success = true, Data = row });
    }

    // GET /api/history?vehicle_id=&from=&to=
    [HttpGet("/api/history")]
    public async Task<IActionResult> GetHistory(
        [FromQuery] int vehicle_id,
        [FromQuery] DateTime from,
        [FromQuery] DateTime to)
    {
        const string sql = @"
            SELECT time, latitude, longitude, speed, heading, ignition, satellites, event_id
            FROM location_history
            WHERE vehicle_id=@VId AND time BETWEEN @From AND @To
              AND latitude != 0 AND longitude != 0
            ORDER BY time ASC";

        using var conn = _db.Open();
        var rows = await conn.QueryAsync<LocationHistory>(sql,
            new { VId = vehicle_id, From = from, To = to });

        return Ok(new ApiResponse<IEnumerable<LocationHistory>>
        {
            Success = true, Data = rows, Count = rows.Count()
        });
    }
}
