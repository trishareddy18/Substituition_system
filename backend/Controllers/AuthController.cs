using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SmartClassSubstitution.Api.Data;
using SmartClassSubstitution.Api.DTOs;
using SmartClassSubstitution.Api.Services;

namespace SmartClassSubstitution.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly LoginRateLimitService _rateLimit;
    private readonly SecurityAuditLogger _audit;

    public AuthController(
        AppDbContext db,
        IConfiguration config,
        LoginRateLimitService rateLimit,
        SecurityAuditLogger audit)
    {
        _db = db;
        _config = config;
        _rateLimit = rateLimit;
        _audit = audit;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
        {
            _audit.LogLoginAttempt(req.Username ?? "", ip, false, "Missing credentials");
            return BadRequest(new { message = "Username and password are required." });
        }

        var rateKey = $"{ip}:{req.Username.Trim().ToLowerInvariant()}";
        if (_rateLimit.IsBlocked(rateKey, out int retryAfter))
        {
            _audit.LogLoginAttempt(req.Username, ip, false, "Rate limited / Brute-force lockout");
            Response.Headers["Retry-After"] = retryAfter.ToString();
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                message = $"Too many failed login attempts. Please try again in {retryAfter} seconds."
            });
        }

        var user = await _db.Users
            .Include(u => u.TeacherProfile)
            .Include(u => u.StudentProfile)
            .ThenInclude(s => s!.ClassRoom)
            .FirstOrDefaultAsync(u =>
                (u.Username == req.Username || u.Email == req.Username) && u.IsActive);

        if (user == null || !PasswordHasher.VerifyPassword(req.Password, user.PasswordHash))
        {
            _rateLimit.RecordFailure(rateKey);
            _audit.LogLoginAttempt(req.Username, ip, false, "Invalid username or password");
            return Unauthorized(new { message = "Invalid username or password." });
        }

        _rateLimit.Reset(rateKey);
        _audit.LogLoginAttempt(user.Username, ip, true, $"Role={user.Role}");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role),
            new("full_name", user.FullName)
        };

        if (user.TeacherProfile != null)
            claims.Add(new Claim("teacher_id", user.TeacherProfile.Id.ToString()));
        if (user.StudentProfile != null)
        {
            claims.Add(new Claim("student_id", user.StudentProfile.Id.ToString()));
            claims.Add(new Claim("class_id", user.StudentProfile.ClassId.ToString()));
        }

        var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
        if (string.IsNullOrWhiteSpace(jwtSecret))
            jwtSecret = _config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtSecret) || jwtSecret.Length < 32)
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Authentication configuration error." });

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddMinutes(int.Parse(_config["Jwt:ExpireMinutes"] ?? "720"));

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: expires,
            signingCredentials: creds
        );

        var tokenStr = new JwtSecurityTokenHandler().WriteToken(token);

        return Ok(new LoginResponse(
            tokenStr,
            user.Id,
            user.Username,
            user.FullName,
            user.Role,
            user.TeacherProfile?.Id,
            user.StudentProfile?.Id,
            user.StudentProfile?.ClassId,
            user.StudentProfile?.ClassRoom?.ClassName
        ));
    }

    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        return Ok(new
        {
            userId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            username = User.Identity?.Name,
            fullName = User.FindFirstValue("full_name"),
            role = User.FindFirstValue(ClaimTypes.Role),
            teacherId = User.FindFirstValue("teacher_id"),
            studentId = User.FindFirstValue("student_id"),
            classId = User.FindFirstValue("class_id")
        });
    }
}
