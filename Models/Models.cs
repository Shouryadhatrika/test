namespace GpsTracking.Models;

// ── Database entities ──────────────────────────────────────────

public class Zone
{
    public int Id { get; set; }
    public string ZoneName { get; set; } = "";
}

public class PoliceStation
{
    public int Id { get; set; }
    public int ZoneId { get; set; }
    public string PsName { get; set; } = "";
    public string? ZoneName { get; set; }
}

public class Vehicle
{
    public int Id { get; set; }
    public string VehicleNo { get; set; } = "";
    public string? Imei { get; set; }
    public int? PsId { get; set; }
    public string VehicleType { get; set; } = "Patrol";
    public bool IsActive { get; set; } = true;
    public string? PsName { get; set; }
    public string? ZoneName { get; set; }
    public string? DriverName { get; set; }
    public string? ContactNumber { get; set; }
}

public class LiveLocation
{
    public int VehicleId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public float Speed { get; set; }
    public float Heading { get; set; }
    public bool Ignition { get; set; }
    public string Status { get; set; } = "NoSignal"; // Running|Idle|Stop|NoSignal
    public string? LocationName { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class LocationHistory
{
    public DateTime Time { get; set; }
    public int VehicleId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public float Speed { get; set; }
    public float Heading { get; set; }
    public bool Ignition { get; set; }
    public int Satellites { get; set; }
    public int GsmSignal { get; set; }
    public float? BatteryVoltage { get; set; }
    public int EventId { get; set; }
}

public class Alert
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public string AlertType { get; set; } = "";
    public string? Message { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? VehicleNo { get; set; }
    public string? PsName { get; set; }
}

public class Geofence
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public double CenterLat { get; set; }
    public double CenterLng { get; set; }
    public int RadiusM { get; set; } = 500;
    public bool IsActive { get; set; } = true;
}

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string Password_Hash { get; set; } = "";
    public string PasswordHash => Password_Hash;
    public string Role { get; set; } = "viewer";
    public int? PsId { get; set; }
    public DateTime? LastLogin { get; set; }
    public bool IsActive { get; set; } = true;
}   

// ── API Request/Response DTOs ──────────────────────────────────

public class LoginRequest
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(50, MinimumLength = 3)]
    public string Username { get; set; } = "";

    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(200, MinimumLength = 4)]
    public string Password { get; set; } = "";
}

/// Matches the frontend's `AuthResponse` type: { token, user }.
public class AuthResponseDto
{
    public string Token { get; set; } = "";
    public UserDto User { get; set; } = new();
}

/// Matches the frontend's `User` type.
public class UserDto
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string? Email { get; set; }
    public int? PsId { get; set; }
}

public class ChangePasswordRequest
{
    [System.ComponentModel.DataAnnotations.Required]
    public string CurrentPassword { get; set; } = "";

    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(200, MinimumLength = 8,
        ErrorMessage = "New password must be at least 8 characters")]
    public string NewPassword { get; set; } = "";
}

public class ApiResponse<T>
{
    public bool Success { get; set; }
    public T? Data { get; set; }
    public string? Message { get; set; }
    public int? Count { get; set; }
}

// ── Vehicle with live status ───────────────────────────────────

public class VehicleWithStatus
{
    public int Id { get; set; }
    public string VehicleNo { get; set; } = "";
    public string VehicleType { get; set; } = "";
    public string? Imei { get; set; }
    public int? PsId { get; set; }
    public string? PsName { get; set; }
    public int? ZoneId { get; set; }
    public string? ZoneName { get; set; }
    public string? DriverName { get; set; }
    public string? ContactNumber { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public float? Speed { get; set; }
    public float? Heading { get; set; }
    public bool? Ignition { get; set; }
    public string Status { get; set; } = "NoSignal";
    public string? Location { get; set; }
    public DateTime? Since { get; set; }
    public DateTime? LastUpdated { get; set; }
    public double? SecondsAgo { get; set; }
}

public class StatusCount
{
    public long Running { get; set; }
    public long Idle { get; set; }
    public long Stop { get; set; }
    public long NoSignal { get; set; }
    public long Total { get; set; }
}

// ── SignalR live update payload ────────────────────────────────

public class LocationUpdate
{
    public int VehicleId { get; set; }
    public string VehicleNo { get; set; } = "";
    public string? PsName { get; set; }
    public string? ZoneName { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public float Speed { get; set; }
    public float Heading { get; set; }
    public bool Ignition { get; set; }
    public string Status { get; set; } = "NoSignal";
    public DateTime UpdatedAt { get; set; }
}

// ── Report result DTOs ─────────────────────────────────────────

public class DistanceReportResult
{
    public double TotalDistanceKm { get; set; }
    public float MaxSpeed { get; set; }
    public float AvgSpeed { get; set; }
    public DateTime? StartTime { get; set; }
    public DateTime? EndTime { get; set; }
}

public class SpeedReportRow
{
    public DateTime Time { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public float Speed { get; set; }
    public float Heading { get; set; }
}

public class StoppageRow
{
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double DurationMin { get; set; }
}

public class DaySummaryRow
{
    public DateTime Hour { get; set; }
    public float MaxSpeed { get; set; }
    public float AvgSpeed { get; set; }
    public long IgnitionOnPings { get; set; }
    public long IgnitionOffPings { get; set; }
}

public class MonthSummaryRow
{
    public DateTime Day { get; set; }
    public float MaxSpeed { get; set; }
    public long ActivePings { get; set; }
    public long TotalPings { get; set; }
}

public class PerformanceResult
{
    public string VehicleNo { get; set; } = "";
    public string? PsName { get; set; }
    public float MaxSpeed { get; set; }
    public float AvgSpeed { get; set; }
    public long IgnitionOnPings { get; set; }
    public long OverspeedEvents { get; set; }
    public double HoursTracked { get; set; }
}

// ── History (matches frontend's HistoryResponse) ────────────────

public class RoutePoint
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public float Speed { get; set; }
    public DateTime Timestamp { get; set; }
}

public class HistorySummary
{
    public string VehicleNo { get; set; } = "";
    public DateTime? StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public string Distance { get; set; } = "0 km";
    public string TravelTime { get; set; } = "0m";
    public string IdleTime { get; set; } = "0m";
    public string StopTime { get; set; } = "0m";
}

public class HistoryResponseDto
{
    public HistorySummary Summary { get; set; } = new();
    public List<RoutePoint> Route { get; set; } = new();
}

// ── Generic report table (matches frontend's ReportResponse) ────

public class ReportTableDto
{
    public List<string> Columns { get; set; } = new();
    public List<Dictionary<string, object?>> Rows { get; set; } = new();
}
