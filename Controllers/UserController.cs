using System.ComponentModel.DataAnnotations;
using Dapper;
using GpsTracking.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Roles = "admin")]
public class UserController : ControllerBase
{
    private readonly DbService _db;
    private readonly ILogger<UserController> _logger;

    public UserController(DbService db, ILogger<UserController> logger)
    {
        _db = db;
        _logger = logger;
    }

    private static readonly string[] ValidRoles = { "admin", "jc", "dcp", "acp", "sho", "viewer" };

    // GET /api/users
    [HttpGet]
    public async Task<IActionResult> List()
    {
        using var conn = _db.Open();
        var users = await conn.QueryAsync(@"
            SELECT u.id, u.username, u.role, u.ps_id, ps.ps_name, u.zone_id, z.zone_name,
                   u.is_active, u.last_login, u.created_at
            FROM users u
            LEFT JOIN police_stations ps ON u.ps_id = ps.id
            LEFT JOIN zones z ON u.zone_id = z.id
            ORDER BY u.username");
        return Ok(users);
    }

    // POST /api/users
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest req)
    {
        if (!ModelState.IsValid)
            return BadRequest(new { message = "Invalid request", errors = ModelState });

        if (!ValidRoles.Contains(req.Role.ToLowerInvariant()))
            return BadRequest(new { message = $"Role must be one of: {string.Join(", ", ValidRoles)}" });

        using var conn = _db.Open();

        var exists = await conn.QueryFirstOrDefaultAsync<int?>(
            "SELECT id FROM users WHERE username = @Username", new { req.Username });
        if (exists != null)
            return Conflict(new { message = "Username already exists" });

        var hash = BCrypt.Net.BCrypt.HashPassword(req.Password, workFactor: 12);

        var id = await conn.ExecuteScalarAsync<int>(@"
            INSERT INTO users (username, password_hash, role, ps_id, zone_id, is_active)
            VALUES (@Username, @Hash, @Role, @PsId, @ZoneId, TRUE)
            RETURNING id",
            new { req.Username, Hash = hash, Role = req.Role.ToLowerInvariant(), req.PsId, req.ZoneId });

        _logger.LogInformation("Admin {Admin} created user {NewUser} (role={Role})",
            User.Identity?.Name, req.Username, req.Role);

        return CreatedAtAction(nameof(List), new { id }, new { id, req.Username, req.Role });
    }

    // PATCH /api/users/{id}/deactivate
    [HttpPatch("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id)
    {
        using var conn = _db.Open();
        var rows = await conn.ExecuteAsync(
            "UPDATE users SET is_active = FALSE WHERE id = @Id", new { Id = id });

        if (rows == 0) return NotFound(new { message = "User not found" });

        _logger.LogInformation("Admin {Admin} deactivated user id={Id}", User.Identity?.Name, id);
        return NoContent();
    }

    // PATCH /api/users/{id}/reactivate
    [HttpPatch("{id:int}/reactivate")]
    public async Task<IActionResult> Reactivate(int id)
    {
        using var conn = _db.Open();
        var rows = await conn.ExecuteAsync(
            "UPDATE users SET is_active = TRUE WHERE id = @Id", new { Id = id });

        if (rows == 0) return NotFound(new { message = "User not found" });
        return NoContent();
    }
}

public class CreateUserRequest
{
    [Required, StringLength(50, MinimumLength = 3)]
    public string Username { get; set; } = "";

    [Required, StringLength(200, MinimumLength = 8,
        ErrorMessage = "Password must be at least 8 characters")]
    public string Password { get; set; } = "";

    [Required]
    public string Role { get; set; } = "";

    /// Set for station-scoped roles (e.g. SHO).
    public int? PsId { get; set; }

    /// Set for zone-scoped roles (e.g. ACP). Leave both null for citywide roles (JC/DCP).
    public int? ZoneId { get; set; }
}
