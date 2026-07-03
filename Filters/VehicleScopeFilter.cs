using Dapper;
using GpsTracking.Data;
using GpsTracking.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GpsTracking.Filters;

/// <summary>
/// Runs on every /api/reports/* request (applied once via
/// [ServiceFilter(typeof(VehicleScopeFilter))] on the controller) and:
///   1. Validates that `from`/`to`, if both present, form a sane range.
///   2. Validates `vehicle_id`, if present, is a positive integer that exists.
///   3. Rejects with 403 if that vehicle falls outside the caller's role-based scope.
/// Centralizing this here means a new report endpoint can't accidentally ship unguarded.
/// </summary>
public class VehicleScopeFilter : IAsyncActionFilter
{
    private readonly DbService _db;
    private readonly ScopeService _scope;

    public VehicleScopeFilter(DbService db, ScopeService scope)
    {
        _db = db;
        _scope = scope;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var query = context.HttpContext.Request.Query;

        if (query.TryGetValue("from", out var fromRaw) && query.TryGetValue("to", out var toRaw) &&
            DateTime.TryParse(fromRaw, out var from) && DateTime.TryParse(toRaw, out var to) &&
            to < from)
        {
            context.Result = new BadRequestObjectResult(new { message = "'to' must not be before 'from'" });
            return;
        }

        if (query.TryGetValue("vehicle_id", out var raw) && int.TryParse(raw, out var vehicleId))
        {
            if (vehicleId <= 0)
            {
                context.Result = new BadRequestObjectResult(new { message = "vehicle_id must be a positive integer" });
                return;
            }

            using var conn = _db.Open();
            var row = await conn.QueryFirstOrDefaultAsync<VehicleScopeRow>(
                @"SELECT v.ps_id AS PsId, ps.zone_id AS ZoneId
                  FROM vehicles v LEFT JOIN police_stations ps ON v.ps_id = ps.id
                  WHERE v.id = @Id", new { Id = vehicleId });

            if (row == null)
            {
                context.Result = new NotFoundObjectResult(new { message = "Vehicle not found" });
                return;
            }

            var scope = _scope.Resolve(context.HttpContext.User);
            if (!_scope.AllowsVehicle(scope, row.ZoneId, row.PsId))
            {
                context.Result = new ForbidResult();
                return;
            }
        }

        await next();
    }

    private class VehicleScopeRow
    {
        public int? PsId { get; set; }
        public int? ZoneId { get; set; }
    }
}
