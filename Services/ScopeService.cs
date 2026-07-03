using System.Security.Claims;

namespace GpsTracking.Services;

/// <summary>
/// Resolves the zone/station a request is allowed to see, based on the caller's JWT claims.
///
/// Convention (adjust if HTP's actual hierarchy differs):
///   - ps_id claim present   -> station-scoped (e.g. SHO): sees only that one station.
///   - zone_id claim present (and no ps_id) -> zone-scoped (e.g. ACP): sees every station in that zone.
///   - neither claim present -> citywide access (e.g. JC/DCP): sees everything.
///
/// A null ZoneId/PsId returned from this class means "no restriction on that dimension" —
/// callers pass it straight into the existing `@ZoneId`/`@PsId` SQL parameters, which already
/// treat NULL as "match anything".
/// </summary>
public class ScopeService
{
    public record Scope(int? ZoneId, int? PsId);

    public Scope Resolve(ClaimsPrincipal user)
    {
        var psIdClaim = user.FindFirst("ps_id")?.Value;
        var zoneIdClaim = user.FindFirst("zone_id")?.Value;

        int? psId = int.TryParse(psIdClaim, out var p) ? p : null;
        int? zoneId = int.TryParse(zoneIdClaim, out var z) ? z : null;

        return new Scope(zoneId, psId);
    }

    /// <summary>
    /// True if the given vehicle's zone/station falls within the caller's scope.
    /// Used to guard per-vehicle endpoints (history, reports) against a scoped user
    /// requesting data for a vehicle outside their station/zone.
    /// </summary>
    public bool AllowsVehicle(Scope scope, int? vehicleZoneId, int? vehiclePsId)
    {
        if (scope.PsId != null) return scope.PsId == vehiclePsId;
        if (scope.ZoneId != null) return scope.ZoneId == vehicleZoneId;
        return true; // citywide access
    }
}
