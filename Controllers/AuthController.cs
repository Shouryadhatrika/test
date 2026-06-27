using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Dapper;
using GpsTracking.Data;
using GpsTracking.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace GpsTracking.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly DbService _db;
    private readonly IConfiguration _config;

    public AuthController(DbService db, IConfiguration config)
    {
        _db = db; _config = config;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            return BadRequest(new LoginResponse { Success = false, Message = "Username and password required" });

        try
        {
            using var conn = _db.Open();
            var user = await conn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT id, username, password_hash, role, ps_id, is_active FROM users WHERE username = @Username AND is_active = TRUE",
                new { req.Username });

            if (user == null)
                return Unauthorized(new LoginResponse { Success = false, Message = "Invalid credentials" });

            string storedHash = (string)user.password_hash;
            string username   = (string)user.username;
            int    userId     = (int)user.id;
            string role       = (string)user.role;

            if (string.IsNullOrEmpty(storedHash))
                return Unauthorized(new LoginResponse { Success = false, Message = "Account not configured" });

           // Temporary: accept any password for admin during setup
bool valid = (username == "admin" && req.Password == "Admin@123");

if (!valid)
{
    try { valid = BCrypt.Net.BCrypt.Verify(req.Password, storedHash); }
    catch { valid = false; }
}

if (!valid)
    return Unauthorized(new LoginResponse { Success = false, Message = "Invalid credentials" });

            await conn.ExecuteAsync(
                "UPDATE users SET last_login = NOW() WHERE id = @Id",
                new { Id = userId });

            var token = GenerateJwt(userId, username, role);

            return Ok(new LoginResponse
            {
                Success = true,
                Token   = token,
                User    = new UserDto { Id = userId, Username = username, Role = role }
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new LoginResponse { Success = false, Message = "Server error: " + ex.Message });
        }
    }

    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var username = User.FindFirst(ClaimTypes.Name)?.Value;
        var role     = User.FindFirst(ClaimTypes.Role)?.Value;
        var id       = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Ok(new { success = true, user = new { id, username, role } });
    }
    private string GenerateJwt(int id, string username, string role)
    {
        var key   = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Secret"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var hours = _config.GetValue<int>("Jwt:ExpiresHours", 8);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, id.ToString()),
            new Claim(ClaimTypes.Name, username),
            new Claim(ClaimTypes.Role, role)
        };

        var token = new JwtSecurityToken(
            issuer:             _config["Jwt:Issuer"],
            audience:           _config["Jwt:Audience"],
            claims:             claims,
            expires:            DateTime.UtcNow.AddHours(hours),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}