using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Dapper;
using GpsTracking.Data;
using GpsTracking.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly DbService _db;
    private readonly IConfiguration _config;
    private readonly ILogger<AuthController> _logger;

    public AuthController(DbService db, IConfiguration config, ILogger<AuthController> logger)
    {
        _db = db;
        _config = config;
        _logger = logger;
    }

    // POST /api/auth/login — returns the frontend's AuthResponse shape directly: { token, user }.
    // Rate-limited to 5 attempts/minute/IP (see Program.cs "login" policy) to slow brute-forcing.
    [HttpPost("login")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        if (!ModelState.IsValid)
            return BadRequest(new { message = "Invalid request", errors = ModelState });

        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            return BadRequest(new { message = "Username and password required" });

        using var conn = _db.Open();
        var user = await conn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT id, username, password_hash, role, ps_id, zone_id, is_active FROM users WHERE username = @Username AND is_active = TRUE",
            new { req.Username });

        // Deliberately identical response whether the username doesn't exist or the
        // password is wrong — don't let the API confirm which usernames are valid.
        if (user == null)
        {
            _logger.LogWarning("Login failed for unknown/inactive username {Username}", req.Username);
            return Unauthorized(new { message = "Invalid credentials" });
        }

        string storedHash = (string)user.password_hash;
        string username   = (string)user.username;
        int    userId     = (int)user.id;
        string role       = (string)user.role;
        int?   psId       = user.ps_id;
        int?   zoneId     = user.zone_id;

        bool valid = !string.IsNullOrEmpty(storedHash);
        if (valid)
        {
            try { valid = BCrypt.Net.BCrypt.Verify(req.Password, storedHash); }
            catch { valid = false; }
        }

        if (!valid)
        {
            _logger.LogWarning("Login failed: bad password for username {Username}", req.Username);
            return Unauthorized(new { message = "Invalid credentials" });
        }

        await conn.ExecuteAsync(
            "UPDATE users SET last_login = NOW() WHERE id = @Id",
            new { Id = userId });

        var token = GenerateJwt(userId, username, role, psId, zoneId);
        _logger.LogInformation("User {Username} (role={Role}) logged in", username, role);

        return Ok(new AuthResponseDto
        {
            Token = token,
            User = new UserDto
            {
                Id = userId,
                Username = username,
                Name = username, // no separate display-name column yet; falls back to username
                Role = role,
                PsId = psId,
            },
        });
    }

    // GET /api/auth/me — returns the frontend's User shape directly.
    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var username = User.FindFirst(ClaimTypes.Name)?.Value ?? "";
        var role     = User.FindFirst(ClaimTypes.Role)?.Value ?? "";
        var idClaim  = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var psIdClaim = User.FindFirst("ps_id")?.Value;
        int.TryParse(idClaim, out var id);
        int.TryParse(psIdClaim, out var psId);

        return Ok(new UserDto
        {
            Id = id,
            Username = username,
            Name = username,
            Role = role,
            PsId = psIdClaim != null ? psId : null,
        });
    }

    // POST /api/auth/change-password — lets the logged-in user rotate their own password.
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
    {
        if (!ModelState.IsValid)
            return BadRequest(new { message = "Invalid request", errors = ModelState });

        var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(idClaim, out var userId))
            return Unauthorized();

        using var conn = _db.Open();
        var currentHash = await conn.QueryFirstOrDefaultAsync<string>(
            "SELECT password_hash FROM users WHERE id = @Id AND is_active = TRUE", new { Id = userId });

        if (currentHash == null)
            return Unauthorized();

        bool valid;
        try { valid = BCrypt.Net.BCrypt.Verify(req.CurrentPassword, currentHash); }
        catch { valid = false; }

        if (!valid)
            return Unauthorized(new { message = "Current password is incorrect" });

        var newHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword, workFactor: 12);
        await conn.ExecuteAsync(
            "UPDATE users SET password_hash = @Hash WHERE id = @Id", new { Hash = newHash, Id = userId });

        _logger.LogInformation("User id={UserId} changed their own password", userId);
        return NoContent();
    }

    private string GenerateJwt(int id, string username, string role, int? psId, int? zoneId)
    {
        var key   = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Secret"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var hours = _config.GetValue<int>("Jwt:ExpiresHours", 8);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, id.ToString()),
            new(ClaimTypes.Name, username),
            new(ClaimTypes.Role, role),
        };
        // Scoping claims: consumed by ScopeService to restrict station/zone-level
        // roles (SHO/ACP) to their own data. Absent entirely for citywide roles (JC/DCP).
        if (psId != null) claims.Add(new Claim("ps_id", psId.Value.ToString()));
        if (zoneId != null) claims.Add(new Claim("zone_id", zoneId.Value.ToString()));

        var token = new JwtSecurityToken(
            issuer:             _config["Jwt:Issuer"],
            audience:           _config["Jwt:Audience"],
            claims:             claims,
            expires:            DateTime.UtcNow.AddHours(hours),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
